using System.IO;
using System.Text.Json;

namespace AutocadAsistan;

/// <summary>Kullanıcı ayarları ve ders ilerlemesi. %APPDATA%\ClaudeAutocadAsistan içinde tutulur.</summary>
public sealed class Ayarlar
{
    public bool TurkceIpucu { get; set; } = true;
    public bool KomutuAnlat { get; set; } = true;
    public bool AcilistaAc { get; set; } = true;
    /// <summary>Bilinmeyen soruda "Yerel yapay zekâya sor" düğmesi gösterilsin mi? (Yalnızca Ollama kuruluysa görünür.)</summary>
    public bool YerelZeka { get; set; } = true;
    public bool KisayolOner { get; set; } = true;
    public Dictionary<string, HashSet<int>> Dersler { get; set; } = new();
    /// <summary>Ders adımlarının hangi dizilişine göre kaydedildiği. 0: 1.2 ve öncesi.</summary>
    public int DersSurumu { get; set; }
    public Kullanim Kullanim { get; set; } = new();

    /// <summary>Kullanıcının öğrettikleri: soru → kart.</summary>
    public Dictionary<string, string> Ogrenilen { get; set; } = new();

    /// <summary>Ayar ve kayıt klasörü. Sınama programı kullanıcının dosyalarına dokunmamak için değiştirir.</summary>
    public static string Klasor { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeAutocadAsistan");
    static string Dosya => Path.Combine(Klasor, "ayarlar.json");

    public static Ayarlar Yukle()
    {
        try { if (File.Exists(Dosya)) return Cozumle(File.ReadAllText(Dosya)); }
        catch (Exception e)
        {
            Gunluk.Yaz("Ayar okunamadı", e);
            // Bozuk dosyanın üstüne yazılmasın; ders ilerlemesi elle kurtarılabilsin
            if (e is JsonException) try { File.Copy(Dosya, Path.Combine(Klasor, "ayarlar-bozuk.json"), true); } catch (Exception h) { Gunluk.Yaz("Bozuk ayar yedeklenemedi", h); }
        }
        return new();
    }

    /// <summary>Eksik ya da null alanları varsayılanlarla doldurarak okur.</summary>
    public static Ayarlar Cozumle(string json)
    {
        var a = JsonSerializer.Deserialize<Ayarlar>(json) ?? new();
        a.Dersler ??= new(); a.Ogrenilen ??= new(); a.Kullanim ??= new(); a.Kullanim.Sayac ??= new(); a.Kullanim.Bilinen ??= new(); a.Kullanim.Oneri ??= ""; a.Kullanim.OneriGunu ??= "";
        foreach (var k in a.Dersler.Where(x => x.Value == null).Select(x => x.Key).ToList()) a.Dersler.Remove(k);
        if (a.DersSurumu < 1)
        {
            // 1.3'te bu derslerin ortasına adım eklendi: (ders, yeni adımın sırası, eski adım sayısı)
            foreach (var (ad, yer, eski) in new[] { ("Basit oda planı", 9, 11), ("Statik 1: Kalıp planı", 16, 19), ("Paftaya yerleştir ve PDF al", 5, 6) })
                if (a.Dersler.TryGetValue(ad, out var h))
                {
                    var yeni = h.Select(x => x >= yer ? x + 1 : x).ToHashSet();
                    if (h.Count >= eski) yeni.Add(yer);      // bitmiş ders bitmiş kalsın
                    a.Dersler[ad] = yeni;
                }
            a.DersSurumu = 1;
        }
        return a;
    }

    public void Kaydet()
    {
        try
        {
            Directory.CreateDirectory(Klasor);
            // Önce yan dosyaya yaz, sonra yerine koy: yazarken AutoCAD kapanırsa eski ayarlar durur
            DersSurumu = 1;
            var gecici = Dosya + ".yeni";
            File.WriteAllText(gecici, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(gecici, Dosya, true);
        }
        catch (Exception e) { Gunluk.Yaz("Ayar kaydedilemedi", e); }
    }

    /// <summary>Açık olan başka bir AutoCAD penceresinin kaydettiklerini alır; yoksa son kaydeden ötekini siler.</summary>
    public void Tazele()
    {
        try
        {
            if (!File.Exists(Dosya)) return;
            var a = Cozumle(File.ReadAllText(Dosya));
            Dersler = a.Dersler; Ogrenilen = a.Ogrenilen;
            TurkceIpucu = a.TurkceIpucu; KomutuAnlat = a.KomutuAnlat; AcilistaAc = a.AcilistaAc; YerelZeka = a.YerelZeka; KisayolOner = a.KisayolOner;
            Kullanim.Bilinen.UnionWith(a.Kullanim.Bilinen);
            foreach (var (k, n) in a.Kullanim.Sayac) Kullanim.Sayac[k] = Math.Max(Kullanim.Sayac.GetValueOrDefault(k), n);
        }
        catch (Exception e) { Gunluk.Yaz("Ayar tazelenemedi", e); }
    }

    /// <summary>Değişikliği dosyanın son hali üzerine uygular ve kaydeder.</summary>
    public void Degistir(Action degisiklik) { Tazele(); degisiklik(); Kaydet(); }

    DateTime _sonKullanimKaydi = DateTime.UtcNow;
    /// <summary>Kullanım sayacını en çok dakikada bir diske yazar.</summary>
    public void KullanimiKaydet(bool hemen = false)
    {
        if (!hemen && (DateTime.UtcNow - _sonKullanimKaydi).TotalSeconds < 60) return;
        _sonKullanimKaydi = DateTime.UtcNow;
        Degistir(() => { });
    }

    public HashSet<int> Biten(string ders) => Dersler.TryGetValue(ders, out var h) ? h : new();

    public void AdimIsaretle(string ders, int adim, bool bitti) => Degistir(() =>
    {
        if (!Dersler.TryGetValue(ders, out var h)) Dersler[ders] = h = new();
        if (bitti) h.Add(adim); else h.Remove(adim);
    });

    /// <summary>Yanıtlanamayan soruları bir metin dosyasında biriktirir; bilgi bankasını genişletmek için kullanılır.</summary>
    public static void AnlasilmayaniYaz(string soru)
    {
        try
        {
            Directory.CreateDirectory(Klasor);
            var yol = Path.Combine(Klasor, "anlasilmayan-sorular.txt");
            if (File.Exists(yol) && new FileInfo(yol).Length > 200_000) return;
            File.AppendAllText(yol, $"{DateTime.Now:yyyy-MM-dd HH:mm}  {soru}\r\n", new System.Text.UTF8Encoding(!File.Exists(yol)));
        }
        catch (Exception e) { Gunluk.Yaz("Soru kaydedilemedi", e); }
    }

    public void DersiSifirla(string ders) => Degistir(() => Dersler.Remove(ders));
}

/// <summary>Sorun kaydı. Yalnızca bu bilgisayarda kalır.</summary>
public static class Gunluk
{
    static readonly HashSet<string> Yazilan = new();
    static readonly object Kilit = new();

    public static string Yol => Path.Combine(Ayarlar.Klasor, "sorun-kaydi.txt");

    public static void Yaz(string mesaj, Exception? e = null)
    {
        try
        {
            lock (Kilit)
            {
                var anahtar = mesaj + e?.GetType().Name + e?.Message;
                if (Yazilan.Count > 400 || !Yazilan.Add(anahtar)) return;   // aynı şeyi tekrar tekrar yazma
                Directory.CreateDirectory(Ayarlar.Klasor);
                if (File.Exists(Yol) && new FileInfo(Yol).Length > 300_000) File.Delete(Yol);
                File.AppendAllText(Yol, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {mesaj}{(e == null ? "" : "\r\n    " + e)}\r\n");
            }
        }
        catch { /* kayıt tutulamıyorsa AutoCAD'i rahatsız etme */ }
    }

    /// <summary>Olay yakalayıcılarını sarar; bir hata AutoCAD'i etkilemesin.</summary>
    public static void Guvenli(string yer, Action is_)
    {
        try { is_(); } catch (Exception e) { Yaz("Hata: " + yer, e); }
    }
}
