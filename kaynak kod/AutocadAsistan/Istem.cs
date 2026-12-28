using System.Text.RegularExpressions;

namespace AutocadAsistan;

/// <summary>Komutun sunduğu bir seçenek: yazılacak harf(ler) ve Türkçesi.</summary>
public sealed record Secenek(string Yaz, string Turkce);

/// <summary>AutoCAD'in o anki sorusunun Türkçesi.</summary>
public sealed record IstemCevirisi(string Metin, IReadOnlyList<Secenek> Secenekler, string Varsayilan);

/// <summary>
/// Komut satırındaki İngilizce istemi Türkçeye çevirir:
/// "Specify next point or [Close/Undo]:" → "Sonraki noktaya tıkla" + C başlangıca kapat, U son adımı geri al.
/// </summary>
public sealed class IstemCevirici
{
    static readonly Regex Koseli = new(@"\[([^\[\]]+)\]", RegexOptions.CultureInvariant);
    static readonly Regex Varsayilan = new(@"<([^<>]*)>", RegexOptions.CultureInvariant);
    static readonly Regex Parantez = new(@"\s*\((hold Ctrl[^)]*|or press ENTER[^)]*)\)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex ShiftEki = new(@"\s+or\s+shift-select.*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex SonEk = new(@"[\s,;:.?]+(or)?[\s,;:.?]*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex Bosluk = new(@"\s+", RegexOptions.CultureInvariant);

    readonly Dictionary<string, string> _istem = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> _secenek = new(StringComparer.Ordinal);
    readonly List<(string bas, string turkce)> _uzunlar;

    public IstemCevirici(IEnumerable<string[]> istemler, IEnumerable<string[]> secenekler)
    {
        foreach (var p in istemler) _istem[p[0]] = p[1];
        foreach (var p in secenekler) _secenek[p[0]] = p[1];
        // Sonuna değişen bir şey gelen istemler: "Enter new value for LTSCALE"
        _uzunlar = _istem.Where(x => !x.Key.Contains('>') && x.Key.Length >= 16).OrderByDescending(x => x.Key.Length).Select(x => (x.Key, x.Value)).ToList();
    }

    /// <summary>İstemin değişmeyen gövdesi: seçenekler, varsayılan değer ve noktalama atılmış hali.</summary>
    public static string Govde(string mesaj)
    {
        var s = SonSatir(mesaj);
        s = Koseli.Replace(s, " "); s = Varsayilan.Replace(s, " "); s = Parantez.Replace(s, " ");
        s = ShiftEki.Replace(Bosluk.Replace(s, " ").Trim(), "");
        string once;
        do { once = s; s = SonEk.Replace(s, "").Trim(); } while (s != once);
        return s;
    }

    // Mesajda önce bilgi satırları olabilir ("Current settings: ..."); asıl soru son dolu satırdır
    static string SonSatir(string m)
    {
        var l = m.Replace("\\n", "\n").Split('\n', '\r').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (l.Count == 0) return "";
        // Seçenekler ayrı satıra düşmüşse birleştir
        return l.Count > 1 && l[^1].StartsWith('[') ? l[^2] + " " + l[^1] : l[^1];
    }

    public IstemCevirisi? Cevir(string komut, string mesaj, IReadOnlyList<string>? anahtarlar = null)
    {
        komut = komut.TrimStart('_', '.', '\'', '-').ToUpperInvariant();
        var satir = SonSatir(mesaj);
        var g = Govde(mesaj);
        string? t = null;
        if (g.Length > 0 && !_istem.TryGetValue(komut + ">" + g, out t) && !_istem.TryGetValue(g, out t))
            foreach (var (bas, tr) in _uzunlar) if (g.StartsWith(bas, StringComparison.OrdinalIgnoreCase)) { t = tr; break; }

        var sec = new List<Secenek>();
        var kelimeler = Koseli.Match(satir) is { Success: true } m ? m.Groups[1].Value.Split('/').Select(x => x.Trim()).ToList() : anahtarlar?.ToList() ?? new();
        foreach (var k in kelimeler)
        {
            if (k.Length == 0 || k == "?") continue;
            var tr = _secenek.GetValueOrDefault(komut + ">" + k) ?? _secenek.GetValueOrDefault(k);
            var yaz = Kisaltma(k);
            if (tr != null && yaz.Length > 0 && sec.All(x => x.Yaz != yaz)) sec.Add(new Secenek(yaz, tr));
        }
        if (t == null && sec.Count == 0) return null;
        return new IstemCevirisi(t ?? "Aşağıdaki seçeneklerden birinin harfini yaz.", sec, VarsayilanOku(komut, satir));
    }

    string VarsayilanOku(string komut, string satir)
    {
        // En sondaki <...>, varsayılan değerdir
        var m = Varsayilan.Matches(satir).LastOrDefault();
        if (m == null) return "";
        var v = m.Groups[1].Value.Trim();
        if (v.Length is 0 or > 30) return "";
        if (_secenek.GetValueOrDefault(komut + ">" + v) is { } a || (a = _secenek.GetValueOrDefault(v)) != null) return a;
        if (Regex.IsMatch(v, @"^-?[\d.,'""/ ]+$", RegexOptions.CultureInvariant)) return v.Trim();
        return v.ToLowerInvariant() switch
        {
            "select all" => "hepsi", "select object" or "select objects" => "nesne seç", "next" or "next object" => "sonraki nesne", "use first point as displacement" => "ilk noktayı mesafe say",
            "exit" => "bitir", "real time" => "sürekli yakınlaştır", "no" => "hayır", "yes" => "evet", _ => "",
        };
    }

    // Yazılması gereken kısım büyük harflerdir: "eXit" → X, "CEnter" → CE, "3P" → 3P
    static string Kisaltma(string k)
    {
        var ilk = k.Split(' ', '(')[0].Length > 0 && !k.Any(char.IsUpper) ? k : k.Split('(')[0];
        var b = new string(ilk.Where(c => char.IsUpper(c) || char.IsDigit(c)).ToArray());
        return b.Length > 0 ? b : k.ToUpperInvariant();
    }
}
