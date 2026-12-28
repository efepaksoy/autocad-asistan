using System.IO;
using System.Reflection;

namespace AutocadAsistan;

public enum Tur { Komut, KisaKomut, Arayuz, Konu }

/// <summary>Bilgi bankasındaki tek bir kart (komut, arayüz öğesi ya da konu).</summary>
public sealed class Kart
{
    public Tur Tur;
    public string Kod = "";          // komutlarda TRIM, diğerlerinde boş
    public string Ad = "";           // Türkçe ad
    public string Kisayol = "";
    public string Grup = "";
    public string Aciklama = "";
    public string NeZaman = "";
    public string Nerede = "";
    public string Degisken = "";     // aç/kapa düğmesinin sistem değişkeni
    public bool SecimiKullanir;
    public bool NumarasizAdim;       // sıra değil, açıklama maddeleri
    public readonly List<string> Adimlar = new();
    public readonly List<string> Ipuclari = new();
    public readonly List<string> Anahtarlar = new();
    public readonly List<string> Sorular = new();
    public readonly List<string> Ilgili = new();
    public readonly List<string> IpucuMetinleri = new();

    /// <summary>Kartı kalıcı olarak tanımlayan ad (öğrenilenleri saklamak için).</summary>
    public string Anahtar => Kod.Length > 0 ? Kod : Ad;
    public string Baslik => Kod.Length > 0 ? $"{Kod} · {Ad}" : Ad;
}

/// <summary>Şeritteki bir düğme: makro kimliği, komutu, yeri.</summary>
public sealed record Makro(string Kimlik, string Komut, string Ad, string Sekme, string Panel);

/// <summary>Bir düğmenin kendine özgü açıklaması (örneğin "Çember: 2 nokta").</summary>
public sealed record Cesit(string Kimlik, string Komut, string Baslik, string Aciklama);

/// <param name="Kontrol">Yapılan işin ölçü şartı (bkz. DersKontrol); boşsa yalnızca komuta bakılır.</param>
public sealed record DersAdimi(string Metin, string[] Komutlar, string Goster, string Kontrol);
public sealed record Ders(string Ad, string Sure, string Aciklama, List<DersAdimi> Adimlar);

/// <summary>Üzerinde beklenen öğe için gösterilecek kısa açıklama.</summary>
public sealed record KisaBilgi(string Baslik, string Aciklama, string Kisayol, Kart? Kart);

public sealed class BilgiBankasi
{
    public readonly List<Kart> Kartlar = new();
    public readonly Dictionary<string, Kart> Komutlar = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, Kart> Kisayollar = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, Makro> Makrolar = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, Cesit> Cesitler = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<Ders> Dersler = new();
    public IstemCevirici Istemler = null!;
    readonly Dictionary<string, List<Makro>> _komutunMakrolari = new(StringComparer.OrdinalIgnoreCase);

    // Aynı işi yapan, adı farklı komutlar
    static readonly Dictionary<string, string> Esdeger = new(StringComparer.OrdinalIgnoreCase)
    {
        ["U"] = "UNDO", ["MREDO"] = "REDO", ["BHATCH"] = "HATCH", ["DTEXT"] = "TEXT", ["RECTANGLE"] = "RECTANG",
        ["QNEW"] = "NEW", ["SAVE"] = "QSAVE", ["PROPERTIESCLOSE"] = "PROPERTIES", ["DDEDIT"] = "TEXTEDIT",
        ["MTEDIT"] = "TEXTEDIT", ["GRIP_STRETCH"] = "STRETCH", ["GRIP_MOVE"] = "MOVE", ["GRIP_ROTATE"] = "ROTATE",
        ["GRIP_SCALE"] = "SCALE", ["GRIP_MIRROR"] = "MIRROR", ["EXTERNALREFERENCESCLOSE"] = "EXTERNALREFERENCES",
        ["XREF"] = "EXTERNALREFERENCES", ["ARRAYCLASSIC"] = "ARRAY", ["CLASSICINSERT"] = "INSERT", ["AI_DRAWORDER"] = "DRAWORDER",
        ["HATCHGENERATEBOUNDARY"] = "BOUNDARY", ["PRINT"] = "PLOT", ["EDITTEXT"] = "TEXTEDIT", ["LAYERCLOSE"] = "LAYER",
        ["CLASSICLAYER"] = "LAYER", ["AIMLEADEREDITADD"] = "MLEADEREDIT", ["AIMLEADEREDITREMOVE"] = "MLEADEREDIT",
        ["GCPARALLEL"] = "GEOMCONSTRAINT", ["OSNAP"] = "DSETTINGS",
    };

    public static BilgiBankasi Yukle()
    {
        var b = new BilgiBankasi();
        b.KartOku(Oku("komutlar.txt"), Tur.Komut);
        foreach (var p in Satirlar("kisa.txt", 5))
            b.Ekle(new Kart { Tur = Tur.KisaKomut, Kod = p[0], Ad = p[1], Kisayol = p[2], Grup = p[3], Aciklama = p[4] });
        b.KartOku(Oku("arayuz.txt"), Tur.Arayuz);
        b.KartOku(Oku("konular.txt"), Tur.Konu);
        b.KartOku(Oku("statik.txt"), Tur.Konu);
        foreach (var p in Satirlar("makrolar.txt", 5))
        {
            var m = new Makro(p[0], p[1], p[2], p[3], p[4]);
            b.Makrolar[m.Kimlik] = m;
        }
        foreach (var p in Satirlar("cesitler.txt", 4))
        {
            b.Cesitler[p[0]] = new Cesit(p[0], p[1], p[2], p[3]);
            if (b.Makrolar.TryGetValue(p[0], out var m) && m.Komut.Length == 0) b.Makrolar[p[0]] = m with { Komut = p[1] };
        }
        foreach (var m in b.Makrolar.Values)
        {
            if (m.Komut.Length == 0) continue;
            if (!b._komutunMakrolari.TryGetValue(m.Komut, out var l)) b._komutunMakrolari[m.Komut] = l = new();
            l.Add(m);
        }
        b.DersOku(Oku("dersler.txt"));
        b.Istemler = new IstemCevirici(Satirlar("istemler.txt", 2), Satirlar("secenekler.txt", 2));
        return b;
    }

    /// <summary>Sık kullanılan Türkçe kelimeler (yazım düzeltici için).</summary>
    public static IEnumerable<string> GunlukKelimeler() =>
        Oku("gunluk-kelimeler.txt").Split('\n').Where(x => x.Length > 0 && x[0] != ';').SelectMany(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(x => x.Trim());

    static string Oku(string ad)
    {
        var a = Assembly.GetExecutingAssembly();
        var tam = a.GetManifestResourceNames().First(n => n.EndsWith("." + ad, StringComparison.OrdinalIgnoreCase));
        using var r = new StreamReader(a.GetManifestResourceStream(tam)!);
        return r.ReadToEnd();
    }

    static IEnumerable<string[]> Satirlar(string ad, int sutun)
    {
        foreach (var ham in Oku(ad).Split('\n'))
        {
            var s = ham.Trim();
            if (s.Length == 0 || s[0] == ';') continue;
            var p = s.Split('|', sutun).Select(x => x.Trim()).ToArray();
            if (p.Length == sutun) yield return p;
        }
    }

    static List<string> Bol(string s, char ayrac) =>
        s.Split(ayrac).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    void KartOku(string metin, Tur tur)
    {
        Kart? k = null;
        foreach (var ham in metin.Split('\n'))
        {
            var s = ham.Trim();
            if (s.Length == 0 || s[0] == ';') continue;
            if (s.StartsWith("# "))
            {
                var p = s[2..].Split('|').Select(x => x.Trim()).ToArray();
                k = tur switch
                {
                    Tur.Komut => new Kart { Tur = tur, Kod = p[0], Ad = p[1], Kisayol = p[2], Grup = p[3] },
                    Tur.Arayuz => new Kart { Tur = tur, Ad = p[0], Kisayol = p[1], Grup = p[2] },
                    _ => new Kart { Tur = tur, Ad = p[0], Grup = p[1] },
                };
                Ekle(k);
                continue;
            }
            if (k == null || s.Length < 3 || s[1] != ':') continue;
            var v = s[2..].Trim();
            switch (s[0])
            {
                case 'd': k.Aciklama = v; break;
                case 'w': k.NeZaman = v; break;
                case 's': k.Adimlar.Add(v); break;
                case 'i': k.Ipuclari.Add(v); break;
                case 'k': k.Anahtarlar.AddRange(Bol(v, ',')); break;
                case 'q': k.Sorular.AddRange(Bol(v, '|')); break;
                case 'r': k.Ilgili.AddRange(Bol(v, ',')); break;
                case 'p': k.SecimiKullanir = v == "1"; break;
                case 'y': k.Nerede = v; break;
                case 'v': k.Degisken = v; break;
                case 'm': k.IpucuMetinleri.AddRange(Bol(v, '|')); break;
            }
        }
    }

    void Ekle(Kart k)
    {
        Kartlar.Add(k);
        if (k.Kod.Length > 0) Komutlar[k.Kod] = k;
        if (k.Kisayol.Length > 0) Kisayollar.TryAdd(k.Kisayol.Replace(" ", ""), k);
    }

    void DersOku(string metin)
    {
        foreach (var ham in metin.Split('\n'))
        {
            var s = ham.Trim();
            if (s.StartsWith("# "))
            {
                var p = s[2..].Split('|').Select(x => x.Trim()).ToArray();
                Dersler.Add(new Ders(p[0], p[1], p[2], new()));
            }
            else if (s.StartsWith("a:"))
            {
                var p = s[2..].Split('|').Select(x => x.Trim()).ToArray();
                Dersler[^1].Adimlar.Add(new DersAdimi(p[0], Bol(p[1], ',').ToArray(), p[2], p.Length > 3 ? p[3] : ""));
            }
        }
    }

    /// <summary>Komut adını sadeleştirip kartını bulur ("_.-LAYER" → LAYER).</summary>
    public Kart? KomutBul(string? ad)
    {
        if (string.IsNullOrWhiteSpace(ad)) return null;
        var s = ad.Trim().TrimStart('\'', '_', '.', '^').ToUpperInvariant();
        int b = s.IndexOfAny(new[] { ' ', ',', ';' });
        if (b > 0) s = s[..b];
        if (Komutlar.TryGetValue(s, out var k)) return k;
        if (Esdeger.TryGetValue(s, out var e) && Komutlar.TryGetValue(e, out k)) return k;
        var t = s.TrimStart('-', '+', '_', '.');
        if (Komutlar.TryGetValue(t, out k)) return k;
        if (Esdeger.TryGetValue(t, out e) && Komutlar.TryGetValue(e, out k)) return k;
        if (t.StartsWith("GC") && t.Length > 4) return Komutlar.GetValueOrDefault("GEOMCONSTRAINT");
        if (t.StartsWith("DC") && t.Length > 4) return Komutlar.GetValueOrDefault("DIMCONSTRAINT");
        return null;
    }

    /// <summary>Komutun şeritteki yeri: "Home › Modify". Yoksa boş.</summary>
    public string SeritYeri(string komut)
    {
        if (!_komutunMakrolari.TryGetValue(komut, out var l)) return "";
        var m = l.FirstOrDefault(x => x.Sekme.Length > 0 && x.Panel.Length > 0);
        return m == null ? "" : $"{m.Sekme} › {m.Panel}";
    }

    public IReadOnlyList<Makro> MakrolariBul(string komut) =>
        _komutunMakrolari.TryGetValue(komut, out var l) ? l : Array.Empty<Makro>();

    /// <summary>
    /// Arayüzde üzerinde beklenen öğeyi tanır. Önce makro kimliğine, sonra komuta,
    /// sonra başlığa, en son durum çubuğu metnine bakar.
    /// </summary>
    public KisaBilgi? OgeBul(string? makroKimligi, string? komut, string? baslik, string? metin)
    {
        if (!string.IsNullOrEmpty(makroKimligi))
        {
            if (Cesitler.TryGetValue(makroKimligi, out var c)) return Cevir(c);
            if (Makrolar.TryGetValue(makroKimligi, out var m) && KomutBul(m.Komut) is { } mk) return Cevir(mk);
        }
        var temizBaslik = Duzle(baslik);
        if (KomutBul(komut) is { } k)
        {
            // Aynı komutun çeşitleri arasında başlığa en çok benzeyeni seç
            if (temizBaslik.Length > 0 && _komutunMakrolari.TryGetValue(k.Kod, out var ms))
            {
                var aranan = temizBaslik.Split(' ').ToHashSet();
                Makro? en = null; double enPuan = 0;
                foreach (var m in ms)
                {
                    var kelime = Duzle(m.Ad).Split(' ').ToHashSet();
                    double p = 2.0 * aranan.Intersect(kelime).Count() / (aranan.Count + kelime.Count);
                    if (p > enPuan) { enPuan = p; en = m; }
                }
                if (en != null && enPuan >= 0.75 && Cesitler.TryGetValue(en.Kimlik, out var c)) return Cevir(c);
            }
            return Cevir(k);
        }
        foreach (var aday in new[] { baslik, metin })
        {
            if (string.IsNullOrWhiteSpace(aday)) continue;
            if (ArayuzBul(aday) is { } a) return Cevir(a);
        }
        if (temizBaslik.Length > 2)
        {
            foreach (var m in Makrolar.Values)
                if (Duzle(m.Ad) == temizBaslik)
                {
                    if (Cesitler.TryGetValue(m.Kimlik, out var c)) return Cevir(c);
                    if (KomutBul(m.Komut) is { } mk) return Cevir(mk);
                }
        }
        return KomutBul(metin) is { } son ? Cevir(son) : null;
    }

    Kart? ArayuzBul(string metin)
    {
        Kart? en = null; int enUzun = 0;
        foreach (var k in Kartlar)
            foreach (var m in k.IpucuMetinleri)
                if (m.Length > enUzun && metin.Contains(m, StringComparison.OrdinalIgnoreCase)) { en = k; enUzun = m.Length; }
        return en;
    }

    KisaBilgi Cevir(Cesit c) => new(c.Baslik, c.Aciklama, "", KomutBul(c.Komut));
    static KisaBilgi Cevir(Kart k) => new(k.Kod.Length > 0 ? k.Ad : k.Ad, k.Aciklama, k.Kisayol, k);

    static string Duzle(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var c = s.Select(x => char.IsLetterOrDigit(x) ? char.ToLowerInvariant(x) : ' ').ToArray();
        return string.Join(' ', new string(c).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
