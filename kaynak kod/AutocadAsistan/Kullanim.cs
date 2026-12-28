namespace AutocadAsistan;

/// <summary>
/// Hangi komutun kaç kez kullanıldığını sayar ve günde bir kısayol önerir.
/// Sayaç yalnızca bu bilgisayardaki ayar dosyasında durur.
/// </summary>
public sealed class Kullanim
{
    public const int EnAz = 5;                                   // bundan az kullanılan komut önerilmez

    public Dictionary<string, int> Sayac { get; set; } = new();
    /// <summary>"Biliyorum" denen komutlar; bir daha önerilmez.</summary>
    public HashSet<string> Bilinen { get; set; } = new();
    public string OneriGunu { get; set; } = "";
    public string Oneri { get; set; } = "";

    public void Say(Kart? k) { if (k is { Kod.Length: > 0 }) Sayac[k.Kod] = Math.Min(Sayac.GetValueOrDefault(k.Kod) + 1, 1_000_000); }

    /// <summary>Bugünün önerisi. Gün içinde değişmez; önerilecek bir şey yoksa null.</summary>
    public Kart? BugununKisayolu(BilgiBankasi b, DateTime simdi)
    {
        var gun = simdi.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (OneriGunu == gun) return Oneri.Length > 0 && !Bilinen.Contains(Oneri) ? b.KomutBul(Oneri) : null;
        var dunku = Oneri;
        // En çok kullanılan; ama dünküyle aynıysa ve başka aday varsa sıradaki
        var aday = Sayac.Where(x => x.Value >= EnAz && !Bilinen.Contains(x.Key)).OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => b.KomutBul(x.Key)).Where(k => k is { Kisayol.Length: > 0 }).Select(k => k!).ToList();
        var k = aday.FirstOrDefault(x => x.Kod != dunku) ?? aday.FirstOrDefault();
        if (k == null) return null;                              // günü harcama; gün içinde aday çıkabilir
        OneriGunu = gun; Oneri = k.Kod;
        return k;
    }

    public List<Kart> EnSik(BilgiBankasi b, int adet) =>
        Sayac.Where(x => x.Value >= 3).OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => b.KomutBul(x.Key)).Where(k => k != null).Select(k => k!).Distinct().Take(adet).ToList();
}
