using System.Globalization;
using System.Text.RegularExpressions;

namespace AutocadAsistan;

/// <summary>
/// Statik projelerdeki kısaltmaları açıklar: "8Ø16", "Ø8/20/10", "S101 30/60", "C30/37", "+3.00".
/// Donatı alanı ve ağırlığını da hesaplar.
/// </summary>
public static class Donati
{
    const RegexOptions R = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
    static readonly Regex Cap = new(@"%%c|\\U\+2205|[∅φΦ⌀ø]|(?<!\p{L})fi\s*(?=\d)", R);
    static readonly Regex Qlu = new(@"(?<=\d)\s*q\s*(?=\d)", R);
    // Adet, ancak kesit ölçüsünün (30/60) ya da eleman numarasının (S101) parçası değilse adettir. k: "2x4Ø16"daki 2
    static readonly Regex Cubuk = new(@"(?:(?<![\p{L}\d.]|[/xX*]\s*|(?<!\p{L})[dhl]\s*=\s*)(?:(?<k>[2-9])\s*[xX*]\s*)?(?<n>\d{1,3})\s*x?\s*)?Ø\s*(?<d>\d{1,2})(?!\d)(?:\s*/\s*(?<a>\d{1,3}(?:[.,]\d+)?))?(?:\s*/\s*(?<b>\d{1,3}(?:[.,]\d+)?))?", R);
    static readonly Regex Eleman = new(@"(?<![\p{L}\d])(?<t>SP|S|K|P|D|T|R|BK)\s?-?(?<no>[A-Z]?\d{1,4})(?![\d.,])(?:\s*[\(\-:]?\s*(?<b>\d{2,4})\s*[/xX*]\s*(?<h>\d{2,4})(?:\s*[/xX*]\s*(?<z>\d{2,4}))?\)?)?", RegexOptions.CultureInvariant);
    static readonly Regex Beton = new(@"(?<!\p{L})C\s?(\d{2,3})\s*/\s*(\d{2,3})(?!\d)", RegexOptions.CultureInvariant);
    static readonly Regex Celik = new(@"(?<![\p{L}\d])(B|S)\s?(420|500|220)\s?([abcABC])?(?![\p{L}\d])", RegexOptions.CultureInvariant);
    static readonly Regex Kot = new(@"(?<![\p{L}\d/])([+\-±])\s?(\d{1,3}[.,]\d{2})(?!\d)", RegexOptions.CultureInvariant);
    static readonly Regex Kalinlik = new(@"(?<![\p{L}])([dh])\s*=\s*(\d{1,3}(?:[.,]\d+)?)(?!\d)", RegexOptions.CultureInvariant);
    static readonly Regex Boy = new(@"(?<![\p{L}])[Ll]\s*=\s*(\d{2,5}|\d{1,3}[.,]\d+)(?![.,]?\d)", RegexOptions.CultureInvariant);

    static readonly HashSet<int> Capler = new() { 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 25, 26, 28, 30, 32, 36, 40 };

    static string S(double v, int b = 2) => v.ToString("0." + new string('#', b), CultureInfo.GetCultureInfo("tr-TR"));
    static double Sayi(string s) => double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);

    /// <summary>Bir çubuğun kesit alanı (cm²).</summary>
    public static double Alan(int cap) => Math.PI * cap * cap / 400.0;

    /// <summary>Bir metre çubuğun ağırlığı (kg).</summary>
    public static double Agirlik(int cap) => cap * cap / 162.0;

    /// <summary>Ondalıklı küçük değerler metre, ötekiler santimetre sayılır: L=4.50 → m, L=450 → cm, d=12.5 → cm.</summary>
    static string BoyBirimi(string s, double sinir)
    {
        int i = s.IndexOfAny(new[] { '.', ',' });
        return i >= 0 && Sayi(s) < sinir && (sinir > 10 || Sayi(s) < 1 || s.Length - i > 2) ? "m" : "cm";
    }

    /// <summary>Sorudaki proje yazılarını atar; geriye asıl istek kalır: "çizgiyi -1.50 kaydırmak" → "çizgiyi kaydırmak".</summary>
    public static string Cikar(string s)
    {
        s = Cubuk.Replace(Duzle(s), " donatı ");
        foreach (var r in new[] { Eleman, Beton, Celik, Kot, Kalinlik, Boy }) s = r.Replace(s, " ");
        return s.Trim();
    }

    static string Duzle(string s)
    {
        s = Regex.Replace(s, @"\\P|[\r\n]+", " ", RegexOptions.CultureInvariant);
        s = Cap.Replace(s, "Ø");
        return Qlu.Replace(s, "Ø").Trim();
    }

    public static Kart? Coz(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin) || metin.Length > 160) return null;
        var s = Duzle(metin);
        var satir = new List<string>(); var not = new List<string>(); var tanim = new List<string>();
        double toplam = 0; int adetli = 0;

        double kolonB = 0, kolonH = 0; int eleman = 0;
        foreach (Match m in Eleman.Matches(s))
        {
            var tur = m.Groups["t"].Value; var no = m.Groups["no"].Value; bool olcu = m.Groups["b"].Success;
            // "S 3", "K 2" gibi kısa eşleşmeler ancak ölçüyle birlikteyse ya da tek başınaysa anlamlı
            if (!olcu && no.Length < 3 && s.Length > m.Length + 14) continue;
            if (!olcu && no.Length < 2) continue;
            if (tur is "S" or "B" && no is "420" or "220" or "500") continue;
            if (tur == "R" && !olcu) continue;               // R25 yarıçap, R257 hasır çelik, R2018 dosya sürümü olabilir
            if (tur == "S" && !olcu && (no is "235" or "275" or "355"))
            {
                satir.Add($"S{no}: çelik yapıda yapı çeliği sınıfı (akma dayanımı {no} MPa); kalıp planında ise {no[0]}. katın {no[1..]} numaralı kolonu.");
                tanim.Add("çelik sınıfı ya da kolon");
                continue;
            }
            eleman++;
            var (ad, acik) = tur switch
            {
                "S" => ("Kolon", "kolon (sütun)"), "K" or "BK" => ("Kiriş", "kiriş"), "P" => ("Perde", "perde (taşıyıcı duvar)"), "D" => ("Döşeme", "döşeme"),
                "T" => ("Temel", "temel"), "SP" => ("Perde", "perde uç kolonu"), _ => ("Radye", "radye temel"),
            };
            var kat = Regex.Match(no, @"^(\d)(\d{2})$", RegexOptions.CultureInvariant);
            satir.Add($"{tur}{no}: {acik}." + (kat.Success ? $" İlk rakam çoğunlukla katı, kalanı eleman numarasını gösterir: {kat.Groups[1].Value}. kat, {kat.Groups[2].Value} numara." : ""));
            tanim.Add(ad.ToLower(CultureInfo.GetCultureInfo("tr-TR")));
            if (!olcu) continue;
            double b = Sayi(m.Groups["b"].Value), h = Sayi(m.Groups["h"].Value);
            if (tur is "S" or "K" or "BK" && b >= 200 && h >= 200) { b /= 10; h /= 10; }   // mm ile yazılmış
            satir.Add(tur switch
            {
                "K" or "BK" => $"{S(b)}/{S(h)}: genişlik {S(b)} cm, yükseklik {S(h)} cm. Yüksekliğe döşeme kalınlığı da dahildir.",
                "T" when m.Groups["z"].Success => $"{S(b)}/{S(h)}/{m.Groups["z"].Value}: planda {S(b)} x {S(h)} cm, kalınlık {m.Groups["z"].Value} cm.",
                _ => $"{S(b)}/{S(h)}: kesit ölçüsü {S(b)} x {S(h)} cm.",
            });
            if (tur == "S") { kolonB = b; kolonH = h; }
        }

        foreach (Match m in Cubuk.Matches(s))
        {
            int d = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            if (d < 4) continue;
            string yazi = m.Value.Trim();
            bool n = m.Groups["n"].Success, a = m.Groups["a"].Success, b = m.Groups["b"].Success;
            if (!Capler.Contains(d)) not.Add($"Ø{d} yaygın bir donatı çapı değil; yazıyı kontrol et.");
            if (a && b)
            {
                double x = Sayi(m.Groups["a"].Value), y = Sayi(m.Groups["b"].Value);
                satir.Add($"{yazi}: {d} mm çaplı etriye. Elemanın uçlarında {S(Math.Min(x, y))} cm, ortasında {S(Math.Max(x, y))} cm arayla konur.");
                not.Add("Uçlardaki sık bölgeye sarılma (sıklaştırma) bölgesi denir; depremde en çok zorlanan yerdir.");
                tanim.Add("etriye");
            }
            else if (a)
            {
                double x = Sayi(m.Groups["a"].Value); if (x <= 0) continue;
                satir.Add($"{yazi}: {(n ? m.Groups["n"].Value + " adet, " : "")}{d} mm çaplı çubuk, {S(x)} cm arayla.");
                satir.Add($"1 metre genişliğe düşen donatı alanı: {S(Alan(d) * 100 / x)} cm²/m.");
                tanim.Add("aralıklı donatı");
            }
            else if (n)
            {
                int k = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) * (m.Groups["k"].Success ? int.Parse(m.Groups["k"].Value, CultureInfo.InvariantCulture) : 1); double al = k * Alan(d);
                satir.Add($"{yazi}: {k} adet, {d} mm çaplı çubuk. Toplam alanı {S(al)} cm², metre ağırlığı {S(k * Agirlik(d))} kg.");
                toplam += al; adetli++;
                tanim.Add("donatı");
            }
            else
            {
                satir.Add($"Ø{d}: {d} mm çaplı donatı çubuğu. Tek çubuğun alanı {S(Alan(d))} cm², metre ağırlığı {S(Agirlik(d))} kg.");
                tanim.Add("donatı");
            }
        }
        // Yazıda birden çok eleman varsa hangi donatının hangisine ait olduğu bilinemez
        if (adetli > 1 && eleman < 2) satir.Add($"Hepsinin toplam alanı: {S(toplam)} cm².");
        if (eleman == 1 && kolonB > 0 && toplam > 0)
        {
            double p = 100 * toplam / (kolonB * kolonH);
            satir.Add($"Donatı oranı: {S(toplam)} / ({S(kolonB)} x {S(kolonH)}) = %{S(p)}.");
            not.Add(p < 1 ? "Kolonda boyuna donatı oranı en az %1 olmalıdır; bu değer altında kalıyor. Eksik okunan donatı var mı bak."
                : p > 4 ? "Kolonda boyuna donatı oranı en çok %4 olmalıdır; bu değer üstünde." : "Kolonda bu oranın %1 ile %4 arasında olması gerekir; uygun.");
        }

        if (Beton.Match(s) is { Success: true } bt)
        {
            satir.Add($"C{bt.Groups[1].Value}/{bt.Groups[2].Value}: beton sınıfı. 28 günlük basınç dayanımı silindir numunede {bt.Groups[1].Value} MPa, küp numunede {bt.Groups[2].Value} MPa.");
            tanim.Add("beton sınıfı");
        }
        foreach (Match c in Celik.Matches(s))
        {
            satir.Add($"{c.Value.Trim()}: donatı çeliği. {c.Groups[2].Value} akma dayanımıdır (MPa)." + (c.Groups[3].Success ? $" {c.Groups[3].Value.ToUpperInvariant()} harfi süneklik sınıfıdır." : ""));
            tanim.Add("çelik sınıfı");
        }
        foreach (Match k in Kot.Matches(s))
        {
            bool sifir = Sayi(k.Groups[2].Value) == 0;
            satir.Add(sifir ? $"{k.Value.Trim()}: sıfır kotu. Bütün yükseklikler buradan ölçülür; çoğunlukla zemin kat döşeme üstüdür."
                : $"{k.Value.Trim()}: kot. Sıfır kotunun {k.Groups[2].Value} m {(k.Groups[1].Value == "-" ? "altında" : "üstünde")} demektir.");
            tanim.Add("kot");
        }
        foreach (Match k in Kalinlik.Matches(s))
        {
            satir.Add($"{k.Value.Trim()}: {(k.Groups[1].Value == "d" ? "döşeme ya da temel kalınlığı" : "yükseklik ya da kalınlık")} {k.Groups[2].Value} {BoyBirimi(k.Groups[2].Value, 10)}.");
            tanim.Add("kalınlık");
        }
        if (adetli > 0 && Boy.Match(s) is { Success: true } l) satir.Add($"{l.Value}: çubuğun toplam kesim boyu {l.Groups[1].Value} {BoyBirimi(l.Groups[1].Value, 20)}.");

        if (satir.Count == 0) return null;
        var kart = new Kart
        {
            Tur = Tur.Konu, Grup = "Statik proje", Ad = Kirp(s), NumarasizAdim = true,
            Aciklama = "Statik projede " + string.Join(", ", tanim.Distinct().Take(3)) + " bilgisi:",
        };
        kart.Adimlar.AddRange(satir);
        kart.Ipuclari.AddRange(not.Distinct());
        return kart;
    }

    static string Kirp(string s)
    {
        s = Regex.Replace(s, @"\s*(ne demek|nedir|ne anlama gel\w*|nasıl okunur|ne|açıkla)\s*\??\s*$", "", R).Trim();
        return s.Length <= 60 ? s : s[..57] + "...";
    }
}
