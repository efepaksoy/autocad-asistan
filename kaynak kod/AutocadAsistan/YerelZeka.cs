using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AutocadAsistan;

/// <summary>Yerel modelin yanıtı.</summary>
/// <param name="Kartlar">Yanıtta adı geçen, bilgi bankasında kartı olan komutlar.</param>
/// <param name="Supheli">Yanıtta komut gibi yazılmış ama bilgi bankasında bulunmayan adlar.</param>
public sealed record ZekaYaniti(string Metin, IReadOnlyList<Kart> Kartlar, IReadOnlyList<string> Supheli);

/// <summary>Kullanıcıya olduğu gibi gösterilebilecek hata.</summary>
public sealed class ZekaHatasi(string mesaj, Exception? ic = null) : Exception(mesaj, ic);

/// <summary>
/// Bu bilgisayarda çalışan Ollama'ya soru sorar. Yalnızca 127.0.0.1 ile konuşur; soru bilgisayardan çıkmaz.
/// Model uydurmasın diye bilgi bankasının ilgili kartları ve bütün komut adları soruyla birlikte verilir,
/// yanıttaki komut adları da bilgi bankasından denetlenir.
/// </summary>
public sealed class YerelZeka
{
    static readonly HttpClient Ag = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(3) }) { Timeout = Timeout.InfiniteTimeSpan };

    // Büyük harfle yazılan ama komut olmayan sözler
    static readonly HashSet<string> KomutDegil = new(StringComparer.Ordinal)
    {
        "ENTER", "CTRL", "SHIFT", "DELETE", "SPACE", "HOME", "ESC", "TAB", "ALT", "PDF", "DWG", "DXF", "DWT", "CTB", "STB", "SHX", "TTF", "ANSI", "ANSI31", "SOLID", "CENTER", "DASHED", "HIDDEN", "CONTINUOUS",
        "BYLAYER", "BYBLOCK", "MODEL", "PAPER", "ALL", "NOT", "ISO", "TBDY", "AUTOCAD", "STANDARD", "AKS", "KOLON", "KIRIS", "OLCU", "YAZI", "DOSEME", "TEMEL", "PERDE", "DONATI", "USB", "EXCEL", "FROM", "M2P", "MTP",
    };
    static readonly Regex Buyuk = new(@"(?<![\p{L}\d_.])[A-Z][A-Z0-9]{2,}(?![\p{L}\d_])(?![\p{L}\d_.]*[a-zçğıöşü])", RegexOptions.CultureInvariant);

    const int EnUzunYonerge = 7500;                              // yaklaşık 3000 belirteç; yanıta yer kalsın
    static readonly TimeSpan IlkBekleme = TimeSpan.FromMinutes(5), AraBekleme = TimeSpan.FromSeconds(60);   // ilk soruda model diskten yüklenir

    readonly BilgiBankasi _b;
    readonly Uri _adres;
    readonly string _komutListesi;
    readonly HashSet<string> _gecen;                             // kartların içinde geçen büyük harfli adlar (MIRRTEXT gibi değişkenler)

    public YerelZeka(BilgiBankasi b, string adres = "http://127.0.0.1:11434/")
    {
        _b = b; _adres = new Uri(adres);
        if (!_adres.IsLoopback) throw new ArgumentException("Yalnızca bu bilgisayardaki sunucu kullanılabilir.", nameof(adres));
        _gecen = b.Kartlar.SelectMany(k => k.Adimlar.Concat(k.Ipuclari).Append(k.Aciklama)).SelectMany(s => Buyuk.Matches(s)).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        _komutListesi = string.Join("; ", b.Kartlar.Where(k => k.Tur == Tur.Komut).Select(k => k.Kod));   // yalnızca sık kullanılanlar: kısa yönerge ekran kartında az yer tutar
    }

    /// <summary>Ollama bu bilgisayarda kurulu mu? (Sunucuya bağlanmaz.)</summary>
    public static bool Kurulu()
    {
        try
        {
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe"))
                || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ollama", "ollama.exe"));
        }
        catch { return false; }
    }

    /// <summary>Kurulu sohbet modelleri; internetteki ("cloud") ve gömme modelleri elenir.</summary>
    public async Task<List<string>> Modeller(CancellationToken iptal = default)
    {
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal); sure.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            using var y = await Ag.GetAsync(new Uri(_adres, "api/tags"), sure.Token).ConfigureAwait(false);
            y.EnsureSuccessStatusCode();
            using var d = JsonDocument.Parse(await y.Content.ReadAsStringAsync(sure.Token).ConfigureAwait(false));
            var l = new List<string>();
            if (d.RootElement.TryGetProperty("models", out var ms) && ms.ValueKind == JsonValueKind.Array)
                foreach (var m in ms.EnumerateArray())
                {
                    var ad = m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    bool uzak = ad.Contains("cloud", StringComparison.OrdinalIgnoreCase) || m.TryGetProperty("remote_host", out var h) && h.ValueKind == JsonValueKind.String && h.GetString()?.Length > 0;
                    if (ad.Length > 0 && !uzak && !ad.Contains("embed", StringComparison.OrdinalIgnoreCase)) l.Add(ad);
                }
            return l;
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        { throw new ZekaHatasi("Ollama çalışmıyor. Başlat menüsünden Ollama'yı aç, birkaç saniye bekleyip yeniden dene.", e); }
        catch (JsonException e) { throw new ZekaHatasi("Ollama'dan beklenmedik bir yanıt geldi.", e); }
    }

    /// <summary>Modele verilen yönerge: kurallar, komut adları ve ilgili kartlar.</summary>
    public string Yonerge(IEnumerable<Kart> kartlar)
    {
        var s = new StringBuilder();
        s.AppendLine("Sen AutoCAD 2027 kullanmayı yeni öğrenen bir inşaat mühendisliği öğrencisine yardım eden bir asistansın. AutoCAD'in arayüzü İngilizcedir.");
        s.AppendLine("Kurallar:");
        s.AppendLine("- Yalnızca Türkçe yaz. En çok 5 kısa, numaralı adım yaz. Giriş ve kapanış cümlesi yazma, tablo ve başlık kullanma.");
        s.AppendLine("- Komut adlarını büyük harfle yaz. KOMUTLAR ve KARTLAR bölümündeki komutları kullan; AutoCAD'de olmayan bir komut adı uydurma.");
        s.AppendLine("- KARTLAR bölümündeki bilgi soruyla ilgiliyse onu esas al; ilgisizse yok say.");
        s.AppendLine("- Emin değilsen \"Bundan emin değilim.\" diye başla. Soru AutoCAD, teknik çizim ya da inşaatla ilgili değilse yalnızca \"Bu konuda yardımcı olamam.\" yaz.");
        s.AppendLine("- Taşıyıcı sistemin güvenli olup olmadığına karar verme; bunu projeyi yapan mühendise bırak.");
        s.AppendLine().Append("KOMUTLAR: ").AppendLine(_komutListesi);
        s.AppendLine().AppendLine("KARTLAR:");
        foreach (var k in kartlar.Take(5))
        {
            s.Append("## ").Append(k.Baslik).Append(k.Kisayol.Length > 0 ? $" (kısayol {k.Kisayol})" : "").AppendLine();
            s.AppendLine(k.Aciklama);
            foreach (var a in k.Adimlar.Concat(k.Ipuclari)) s.Append("- ").AppendLine(a);
            if (s.Length > EnUzunYonerge) break;
        }
        return s.Length > EnUzunYonerge ? s.ToString(0, EnUzunYonerge) : s.ToString();
    }

    /// <summary>Soruyu sorar; yanıt yazıldıkça <paramref name="ilerleme"/> o ana kadarki metinle (arka planda) çağrılır.</summary>
    public async Task<ZekaYaniti> Sor(string soru, IReadOnlyList<Kart> kartlar, string model, Action<string>? ilerleme = null, CancellationToken iptal = default)
    {
        var govde = JsonSerializer.Serialize(new
        {
            model, stream = true, think = false, keep_alive = "3m",      // ekran kartı belleğini AutoCAD'e geri bırak
            options = new { temperature = 0.2, num_ctx = 4096, num_predict = 400 },
            messages = new object[] { new { role = "system", content = Yonerge(kartlar) }, new { role = "user", content = soru } },
        });
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal); sure.CancelAfter(IlkBekleme);
        var metin = new StringBuilder();
        try
        {
            using var istek = new HttpRequestMessage(HttpMethod.Post, new Uri(_adres, "api/chat")) { Content = new StringContent(govde, Encoding.UTF8, "application/json") };
            using var y = await Ag.SendAsync(istek, HttpCompletionOption.ResponseHeadersRead, sure.Token).ConfigureAwait(false);
            if (!y.IsSuccessStatusCode) throw new ZekaHatasi($"Ollama yanıt veremedi ({(int)y.StatusCode}). {HataOku(await y.Content.ReadAsStringAsync(sure.Token).ConfigureAwait(false))}".Trim());
            using var r = new StreamReader(await y.Content.ReadAsStreamAsync(sure.Token).ConfigureAwait(false), Encoding.UTF8);
            var son = DateTime.MinValue;
            while (await r.ReadLineAsync(sure.Token).ConfigureAwait(false) is { } satir)
            {
                sure.CancelAfter(AraBekleme);
                if (satir.Length == 0) continue;
                using var d = JsonDocument.Parse(satir); var k = d.RootElement;
                if (k.TryGetProperty("error", out var h)) throw new ZekaHatasi("Ollama hata verdi: " + h);
                if (k.TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c)) metin.Append(c.GetString());
                if (ilerleme != null && (DateTime.UtcNow - son).TotalMilliseconds > 120) { son = DateTime.UtcNow; ilerleme(Temizle(metin.ToString())); }
                if (k.TryGetProperty("done", out var b) && b.ValueKind == JsonValueKind.True) break;
            }
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested) { throw; }
        catch (OperationCanceledException e) { throw new ZekaHatasi("Model zamanında yanıt vermedi. Bilgisayar meşgul olabilir ya da model bu bilgisayar için büyük.", e); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw new ZekaHatasi("Ollama ile bağlantı koptu. Çalıştığından emin olup yeniden dene.", e); }
        catch (JsonException e) { throw new ZekaHatasi("Ollama'dan beklenmedik bir yanıt geldi.", e); }
        var t = Temizle(metin.ToString());
        if (t.Length == 0) throw new ZekaHatasi("Model boş yanıt verdi. Soruyu başka kelimelerle yazmayı dene.");
        var (bilinen, supheli) = Denetle(t);
        return new ZekaYaniti(t, bilinen, supheli);
    }

    static string HataOku(string govde)
    {
        try { using var d = JsonDocument.Parse(govde); return d.RootElement.TryGetProperty("error", out var h) ? h.ToString() : ""; } catch (JsonException) { return ""; }
    }

    /// <summary>Düşünme bölümünü ve Markdown işaretlerini atar.</summary>
    public static string Temizle(string s)
    {
        s = Regex.Replace(s, @"<think>.*?(</think>|$)", "", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        s = Regex.Replace(s, @"\*\*|__|`", "", RegexOptions.CultureInvariant);
        s = Regex.Replace(s, @"^\s*#+\s*", "", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        s = Regex.Replace(s, @"^(\s*)[*-]\s+", "$1• ", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        return Regex.Replace(s, @"(\r?\n){2,}", "\n", RegexOptions.CultureInvariant).Trim();
    }

    /// <summary>Yanıttaki komut adlarını bilgi bankasında arar.</summary>
    public (List<Kart> bilinen, List<string> supheli) Denetle(string metin)
    {
        var bilinen = new List<Kart>(); var supheli = new List<string>();
        foreach (Match m in Buyuk.Matches(metin))
        {
            var ad = m.Value;
            if (_b.KomutBul(ad) is { } k) { if (!bilinen.Contains(k)) bilinen.Add(k); }
            else if (!KomutDegil.Contains(ad) && ad.Length >= 4 && !_b.Kisayollar.ContainsKey(ad) && !_gecen.Contains(ad) && !supheli.Contains(ad)) supheli.Add(ad);
        }
        return (bilinen, supheli);
    }
}
