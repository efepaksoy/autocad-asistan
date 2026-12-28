using System.Globalization;

namespace AutocadAsistan;

/// <summary>Denetim için çizimden okunan sade nesne bilgisi (AutoCAD'den bağımsız).</summary>
public sealed class Nesne
{
    public long Kimlik;
    public string Tur = "";
    public string Katman = "0";
    public bool RenkKatmandan = true;
    public bool Kapali;
    public bool DuzParcali = true;                       // yay içermiyor
    public List<(double x, double y)> Noktalar = new();  // çizgi ve polyline köşeleri, yayda iki uç
    public double MinX, MinY, MaxX, MaxY;
    public string Metin = "";
    public bool ShxFont;
    public bool OlcuElle;                                // ölçü yazısı elle değiştirilmiş
    public double Yaricap;
    public double Z;                                     // üst üste kopya ararken katları ayırmak için
    public string Imza = "";                             // blok adı, açısı, ölçeği; yazı içeriği; yayın açıları
    public bool Yuksekte;                                // Z değeri sıfır değil
    public List<double> Yaylar = new();                  // polyline parçalarının yay katsayıları (bulge); düzse boş
}

public sealed class CizimVerisi
{
    public List<Nesne> Nesneler = new();
    public int Birim;                                    // INSUNITS
    public bool Kayitli = true;
    public List<string> KilitsizPaftalar = new();
    public bool Kesildi;                                 // çok büyük çizim: yalnızca ilk kısmı okundu
}

public sealed record Yer(double X1, double Y1, double X2, double Y2, long[] Kimlikler);
public sealed record Bulgu(string Baslik, string Neden, string Cozum, string Komut, bool Hata, IReadOnlyList<Yer> Yerler);

/// <summary>Yeni başlayanların sık yaptığı hataları çizimde arar. Çizimi değiştirmez.</summary>
public static class Denetim
{
    static string N(int n) => n.ToString("N0", CultureInfo.GetCultureInfo("tr-TR"));

    public static (List<Bulgu> bulgular, List<string> temiz) Yap(CizimVerisi c)
    {
        var b = new List<Bulgu>(); var temiz = new List<string>();
        var n = c.Nesneler;
        void Ekle(bool var, Func<Bulgu> f, string iyi) { if (var) b.Add(f()); else temiz.Add(iyi); }

        var parcalar = Parcalar(n);
        var boylar = parcalar.Select(p => p.Boy).Where(x => x > 0).OrderBy(x => x).ToList();
        double ortanca = boylar.Count > 0 ? boylar[boylar.Count / 2] : 0;
        // Unutulan köşe boşluğu birkaç milimetredir; paspayı kadar (3 cm) içeride biten donatı boşluk sayılmasın
        // Birim mm görünüyorsa çizim cm ile de yapılmış olabilir (şablonun varsayılanı mm); orada oran daha dar tutulur
        double pay = c.Birim switch { 5 => Math.Min(ortanca * 0.01, 1.2), 6 => Math.Min(ortanca * 0.01, 0.012), 4 => Math.Min(ortanca * 0.003, 12), _ => ortanca * 0.003 };

        var bosluk = Bosluklar(n, parcalar, pay);
        Ekle(bosluk.Count > 0, () => new Bulgu($"{N(bosluk.Count)} yerde çizgiler tam birleşmiyor",
            "Arada gözle görülmeyecek kadar küçük boşluk var. Tarama yapılamaz, alan yanlış çıkar.",
            "Köşede birleşecekse FILLET (F) yazıp yarıçapı 0 yap ve iki çizgiye tıkla. Başka bir çizgiye değecekse EXTEND (EX) kullan. Çizerken F3 açık olsun.", "FILLET", true, bosluk), "Çizgi uçları birleşiyor");

        var egik = Egikler(parcalar, pay);
        Ekle(egik.Count > 0, () => new Bulgu($"{N(egik.Count)} çizgi neredeyse yatay ya da düşey ama tam değil",
            "Dik mod kapalıyken çizilmiş olabilir. Ölçüler küsuratlı çıkar, paralel çizgiler kayar.",
            "Çizgiyi silip F8 (dik mod) açıkken yeniden çiz ya da ucundaki mavi tutamacı F8 açıkken düzelt.", "", true, egik), "Yatay ve düşey çizgiler düzgün");

        var cift = Ciftler(n);
        Ekle(cift.Count > 0, () => new Bulgu($"{N(cift.Count)} nesne başka bir nesnenin tam üstünde",
            "Aynı çizgi iki kez çizilmiş. Metrajda uzunluklar iki kat çıkar, silince alttaki kalır.",
            "OVERKILL yazıp ALL ile bütün çizimi seç, Enter'a bas ve OK de.", "OVERKILL", true, cift), "Üst üste binen kopya yok");

        var yuksek = n.Where(x => x.Yuksekte).ToList();
        // 3B çalışılan çizimde Z değeri bilerek verilir
        bool ucBoyutlu = n.Any(x => x.Tur is "3DSOLID" or "MESH" or "3DFACE" || x.Tur.Contains("SURFACE", StringComparison.Ordinal)) || yuksek.Count > n.Count / 2;
        Ekle(yuksek.Count > 0 && !ucBoyutlu, () => new Bulgu($"{N(yuksek.Count)} nesne farklı yükseklikte (Z sıfır değil)",
            "Üstten bakınca fark edilmez ama FILLET ve tarama çalışmaz, ölçülen mesafe yanlış çıkar.",
            "FLATTEN yaz, nesneleri seçip Enter'a bas, gizli çizgi sorusuna da Enter de. Tek nesne için Ctrl+1'de Start Z, End Z ya da Elevation değerini 0 yap.", "FLATTEN", true, Topla(yuksek)), "Bütün nesneler aynı düzlemde");

        var kisa = parcalar.Where(p => p.Tek && p.Boy < Math.Max(ortanca * 0.0005, 1e-9)).ToList();
        Ekle(kisa.Count > 0, () => new Bulgu($"{N(kisa.Count)} çizginin boyu yok denecek kadar kısa",
            "Aynı noktaya iki kez tıklanınca oluşur. Görünmez ama seçimleri ve taramayı bozar.",
            "Göster düğmesiyle seçip Delete'e bas.", "", false, kisa.Select(p => p.Yer(ortanca * 0.05)).ToList()), "Boyu sıfır olan çizgi yok");

        var elle = n.Where(x => x.OlcuElle).ToList();
        Ekle(elle.Count > 0, () => new Bulgu($"{N(elle.Count)} ölçünün yazısı elle değiştirilmiş",
            "Yazan sayı gerçek uzunluk değil. Çizim değişse de bu yazı güncellenmez.",
            "Ölçüyü seçip Ctrl+1'e bas, Text override satırını boşalt. Uzunluk yanlışsa çizimi düzelt, yazıyı değil.", "PROPERTIES", true, elle.Select(KutuYeri).ToList()), "Ölçüler gerçek değeri gösteriyor");

        var cizilen = n.Where(x => x.Tur is not "VIEWPORT").ToList();
        var sifir = cizilen.Where(x => x.Katman == "0").ToList();
        Ekle(cizilen.Count >= 8 && sifir.Count > 0, () => new Bulgu(
            sifir.Count == cizilen.Count ? "Her şey 0 katmanında" : $"{N(sifir.Count)} nesne 0 katmanında",
            "Aks, kolon ve ölçüleri ayrı ayrı gizleyemez, renk ve kalınlık veremezsin.",
            "LA ile AKS, KOLON, KIRIS, OLCU gibi katmanlar aç. Nesneleri seçip Home sekmesindeki katman listesinden doğru katmanı seç.", "LAYER", sifir.Count == cizilen.Count, Topla(sifir)), "Nesneler katmanlara ayrılmış");

        var defp = cizilen.Where(x => x.Katman.Equals("Defpoints", StringComparison.OrdinalIgnoreCase)).ToList();
        Ekle(defp.Count > 0, () => new Bulgu($"{N(defp.Count)} nesne Defpoints katmanında",
            "Bu katmandaki hiçbir şey yazdırılmaz; ekranda görünür, PDF'te çıkmaz.",
            "Nesneleri seçip katman listesinden başka bir katman seç.", "LAYMCH", true, Topla(defp)), "Yazdırılmayan katmanda nesne yok");

        var renk = cizilen.Where(x => !x.RenkKatmandan).ToList();
        Ekle(renk.Count > 0, () => new Bulgu($"{N(renk.Count)} nesnenin rengi katmanından gelmiyor",
            "Katmanın rengini değiştirince bu nesneler değişmez.",
            "SETBYLAYER yazıp nesneleri seç, sorulara Y de.", "SETBYLAYER", false, Topla(renk)), "Renkler katmandan geliyor");

        var uzak = Uzaktakiler(cizilen);
        Ekle(uzak.Count > 0, () => new Bulgu($"{N(uzak.Count)} nesne çizimden çok uzakta kalmış",
            "Tamamını göster deyince çizim ekranda nokta gibi görünür.",
            "Göster düğmesiyle bak. Gereksizse Delete'e bas, gerekliyse M ile yanına taşı.", "", true, uzak), "Uzakta unutulmuş nesne yok");

        var harf = n.Where(x => x.ShxFont && x.Metin.IndexOfAny("ğĞşŞıİ".ToCharArray()) >= 0).ToList();
        Ekle(harf.Count > 0, () => new Bulgu($"{N(harf.Count)} yazıda Türkçe harfler başka bilgisayarda bozulabilir",
            "Yazı stilindeki SHX fontu ğ, ş, ı ve İ harflerini içermeyebilir.",
            "ST yazıp stili seç, Font Name olarak Arial seç, Apply de.", "STYLE", false, Topla(harf)), "Yazı fontları Türkçe harflere uygun");

        Ekle(c.Birim is 0 or 1 or 2, () => new Bulgu(c.Birim == 0 ? "Çizim birimi seçilmemiş" : "Çizim birimi inç görünüyor",
            "Başka çizimden blok ya da altlık alınca yanlış boyutta gelir.",
            "UN yazıp Insertion scale değerini çizdiğin birime getir: Centimeters ya da Meters. Yeni çizimleri acadiso.dwt ile aç.", "UNITS", false, Array.Empty<Yer>()), "Çizim birimi ayarlı");

        Ekle(c.KilitsizPaftalar.Count > 0, () => new Bulgu("Pafta penceresinin ölçeği kilitli değil: " + string.Join(", ", c.KilitsizPaftalar.Take(3)),
            "Pencerenin içinde tekerleği çevirince 1/50 gibi ölçek bozulur, çıktı yanlış ölçekte olur.",
            "Layout'a geç, pencerenin çerçevesini seç ve durum çubuğundaki kilit simgesine bas.", "", false, Array.Empty<Yer>()), "Pafta pencereleri kilitli");

        Ekle(!c.Kayitli, () => new Bulgu("Çizim hiç kaydedilmemiş", "AutoCAD beklenmedik biçimde kapanırsa çizim kaybolabilir.", "Ctrl+S'ye bas, ad ver.", "QSAVE", false, Array.Empty<Yer>()), "Çizim kayıtlı");

        return (b.OrderByDescending(x => x.Hata).ToList(), temiz);
    }

    // ---------- Yardımcılar ----------

    sealed record Parca(double X1, double Y1, double X2, double Y2, long Kimlik, bool Tek)
    {
        public double Boy => Math.Sqrt((X2 - X1) * (X2 - X1) + (Y2 - Y1) * (Y2 - Y1));
        public Yer Yer(double pay = 0) => new(Math.Min(X1, X2) - pay, Math.Min(Y1, Y2) - pay, Math.Max(X1, X2) + pay, Math.Max(Y1, Y2) + pay, new[] { Kimlik });
    }

    static List<Parca> Parcalar(List<Nesne> n)
    {
        var l = new List<Parca>();
        foreach (var x in n)
        {
            if (x.Tur == "LINE" && x.Noktalar.Count == 2) l.Add(new(x.Noktalar[0].x, x.Noktalar[0].y, x.Noktalar[1].x, x.Noktalar[1].y, x.Kimlik, true));
            else if (x.Tur == "LWPOLYLINE" && x.DuzParcali)
            {
                for (int i = 0; i + 1 < x.Noktalar.Count; i++) l.Add(new(x.Noktalar[i].x, x.Noktalar[i].y, x.Noktalar[i + 1].x, x.Noktalar[i + 1].y, x.Kimlik, false));
                if (x.Kapali && x.Noktalar.Count > 2) l.Add(new(x.Noktalar[^1].x, x.Noktalar[^1].y, x.Noktalar[0].x, x.Noktalar[0].y, x.Kimlik, false));
            }
        }
        return l;
    }

    static Yer KutuYeri(Nesne x) => new(x.MinX, x.MinY, x.MaxX, x.MaxY, new[] { x.Kimlik });

    static List<Yer> Topla(List<Nesne> l) =>
        l.Count == 0 ? new() : new() { new Yer(l.Min(x => x.MinX), l.Min(x => x.MinY), l.Max(x => x.MaxX), l.Max(x => x.MaxY), l.Take(5000).Select(x => x.Kimlik).ToArray()) };

    static List<Yer> Egikler(List<Parca> p, double pay)
    {
        var l = new List<Yer>();
        foreach (var x in p)
        {
            double dx = Math.Abs(x.X2 - x.X1), dy = Math.Abs(x.Y2 - x.Y1);
            if (x.Boy <= pay || x.Boy == 0) continue;
            double sapma = Math.Atan2(Math.Min(dx, dy), Math.Max(dx, dy)) * 180 / Math.PI;
            if (sapma > 0.005 && sapma < 1.0) l.Add(x.Yer(x.Boy * 0.05));
        }
        return l;
    }

    static List<Yer> Ciftler(List<Nesne> n)
    {
        var gorulen = new HashSet<string>(); var l = new List<Yer>();
        foreach (var x in n)
        {
            string? k = null;
            string R(double v) => (Math.Round(v, 4) + 0.0).ToString("R", CultureInfo.InvariantCulture);   // + 0.0: "-0" ile "0" aynı sayılsın
            string P((double x, double y) p) => R(p.x) + "," + R(p.y);
            if (x.Tur == "LINE" && x.Noktalar.Count == 2)
            {
                var a = P(x.Noktalar[0]); var b = P(x.Noktalar[1]); if (a == b) continue;
                k = "L" + (string.CompareOrdinal(a, b) < 0 ? a + b : b + a);
            }
            else if (x.Tur == "CIRCLE") k = "C" + P(x.Noktalar.FirstOrDefault()) + "r" + Math.Round(x.Yaricap, 4);
            else if (x.Tur == "LWPOLYLINE" && x.Noktalar.Count > 1) k = "P" + CokluAnahtar(x.Noktalar.Select(P).ToList(), x.Yaylar.Select(R).ToList(), x.Kapali);
            else if (x.Tur == "INSERT" && x.Noktalar.Count == 1) k = "I" + x.Imza + P(x.Noktalar[0]);
            else if (x.Tur is "ARC" or "TEXT" or "MTEXT" && x.Imza.Length > 0) k = x.Tur + x.Imza;
            // Aks ile duvar kenarının çakışması bilinçlidir ve OVERKILL de farklı katmandakileri birleştirmez
            if (k != null && !gorulen.Add(x.Katman + "|" + R(x.Z) + "|" + k)) l.Add(KutuYeri(x));
        }
        return l;
    }

    /// <summary>
    /// Aynı yolu izleyen polyline'lara, çizilme yönü ve başlangıç köşesi farklı olsa da aynı anahtarı verir.
    /// Köşeleri aynı ama sırası farklı olanlar (dikdörtgen ile kum saati) ayrı kalır.
    /// </summary>
    static string CokluAnahtar(List<string> n, List<string> yay, bool kapali)
    {
        if (kapali && n.Count > 2 && n[0] == n[^1]) { n.RemoveAt(n.Count - 1); if (yay.Count > n.Count) yay.RemoveAt(yay.Count - 1); }
        int c = n.Count;
        string Y(int i) => i < yay.Count && yay[i] != "0" ? yay[i] : "";
        string Ters(string y) => y.Length == 0 ? "" : y[0] == '-' ? y[1..] : "-" + y;
        var ileri = Enumerable.Range(0, c).Select(i => n[i] + "~" + (kapali || i + 1 < c ? Y(i) : "")).ToList();
        // Tersten gidince her köşeden sonra gelen parça, bir önceki parçadır ve yayı ters döner
        var geri = Enumerable.Range(0, c).Select(i => c - 1 - i).Select(i => n[i] + "~" + (i > 0 ? Ters(Y(i - 1)) : kapali ? Ters(Y(c - 1)) : "")).ToList();
        string Dizi(List<string> l)
        {
            if (!kapali) return string.Join(";", l);
            int b = 0; for (int i = 1; i < c; i++) if (string.CompareOrdinal(l[i], l[b]) < 0) b = i;
            return string.Join(";", l.Skip(b).Concat(l.Take(b)));
        }
        string x = Dizi(ileri), z = Dizi(geri);
        return (kapali ? "K" : "A") + (string.CompareOrdinal(x, z) < 0 ? x : z);
    }

    /// <summary>Boşta kalan çizgi uçlarından, başka bir uca ya da çizgiye çok yakın olup değmeyenleri bulur.</summary>
    static List<Yer> Bosluklar(List<Nesne> n, List<Parca> p, double pay)
    {
        var l = new List<Yer>();
        if (pay <= 0) return l;
        double eps = pay * 1e-5, g = pay * 4;
        (long, long) H(double x, double y) => ((long)Math.Floor(x / g), (long)Math.Floor(y / g));

        var uclar = new List<(double x, double y, long id, double boy)>();
        foreach (var x in n)
        {
            if (x.Kapali || x.Noktalar.Count < 2 || x.Tur is not ("LINE" or "LWPOLYLINE" or "ARC")) continue;
            double boy = 0; for (int i = 0; i + 1 < x.Noktalar.Count; i++) boy += Math.Sqrt(Math.Pow(x.Noktalar[i + 1].x - x.Noktalar[i].x, 2) + Math.Pow(x.Noktalar[i + 1].y - x.Noktalar[i].y, 2));
            if (boy <= pay) continue;
            uclar.Add((x.Noktalar[0].x, x.Noktalar[0].y, x.Kimlik, boy)); uclar.Add((x.Noktalar[^1].x, x.Noktalar[^1].y, x.Kimlik, boy));
        }
        var hucre = uclar.Select((u, i) => (u, i)).ToLookup(t => H(t.u.x, t.u.y), t => t.i);
        // Parçaları, uçlarının çevresindeki hücrelerde aramak yetmez; uzun parça birçok hücreden geçer.
        // Bu yüzden x'e göre sıralı kutularla ele.
        var sirali = p.Where(s => s.Boy > 0).Select(s => (s, a: Math.Min(s.X1, s.X2) - pay, b: Math.Max(s.X1, s.X2) + pay)).OrderBy(t => t.a).ToArray();
        var bas = sirali.Select(t => t.a).ToArray();
        var enB = new double[sirali.Length]; double mb = double.NegativeInfinity;
        for (int i = 0; i < sirali.Length; i++) enB[i] = mb = Math.Max(mb, sirali[i].b);

        var bildirilen = new HashSet<(long, long)>();
        for (int i = 0; i < uclar.Count; i++)
        {
            var u = uclar[i]; double en = double.PositiveInfinity; long esId = 0; bool degiyor = false;
            var (hx, hy) = H(u.x, u.y);
            for (long a = hx - 1; a <= hx + 1 && !degiyor; a++)
                for (long c = hy - 1; c <= hy + 1 && !degiyor; c++)
                    foreach (var j in hucre[(a, c)])
                    {
                        if (j == i) continue;
                        var v = uclar[j]; double d = Math.Sqrt((v.x - u.x) * (v.x - u.x) + (v.y - u.y) * (v.y - u.y));
                        if (v.id == u.id && d > eps && u.boy < pay * 20) continue;
                        if (d <= eps) { degiyor = true; break; }
                        if (d < en) { en = d; esId = v.id; }
                    }
            if (degiyor) continue;
            int k = Array.BinarySearch(bas, u.x); if (k < 0) k = ~k; else while (k < bas.Length && bas[k] <= u.x) k++;
            for (int j = k - 1; j >= 0 && enB[j] >= u.x; j--)
            {
                var (s, _, b) = sirali[j];
                if (b < u.x || s.Kimlik == u.id || u.y < Math.Min(s.Y1, s.Y2) - pay || u.y > Math.Max(s.Y1, s.Y2) + pay) continue;
                double d = Uzaklik(u.x, u.y, s);
                if (d <= eps) { degiyor = true; break; }
                if (d < en) { en = d; esId = s.Kimlik; }
            }
            if (degiyor || en > pay || en > u.boy * 0.05) continue;
            // Aynı boşluğu iki uçtan iki kez bildirme
            var h2 = ((long)Math.Round(u.x / (pay * 3)), (long)Math.Round(u.y / (pay * 3)));
            bool yeni = true;
            for (long a = -1; a <= 1; a++) for (long c = -1; c <= 1; c++) if (bildirilen.Contains((h2.Item1 + a, h2.Item2 + c))) yeni = false;
            if (!yeni) continue;
            bildirilen.Add(h2);
            double w = Math.Max(en * 12, pay * 0.5);
            l.Add(new Yer(u.x - w, u.y - w, u.x + w, u.y + w, esId == u.id ? new[] { u.id } : new[] { u.id, esId }));
        }
        return l;
    }

    static double Uzaklik(double x, double y, Parca s)
    {
        double dx = s.X2 - s.X1, dy = s.Y2 - s.Y1, k = dx * dx + dy * dy;
        double t = k > 0 ? Math.Clamp(((x - s.X1) * dx + (y - s.Y1) * dy) / k, 0, 1) : 0;
        double a = s.X1 + t * dx - x, b = s.Y1 + t * dy - y;
        return Math.Sqrt(a * a + b * b);
    }

    static List<Yer> Uzaktakiler(List<Nesne> n)
    {
        if (n.Count < 20) return new();
        double Orta(IEnumerable<double> v) { var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }
        double mx = Orta(n.Select(x => (x.MinX + x.MaxX) / 2)), my = Orta(n.Select(x => (x.MinY + x.MaxY) / 2));
        double D(Nesne x) => Math.Max(Math.Abs((x.MinX + x.MaxX) / 2 - mx), Math.Abs((x.MinY + x.MaxY) / 2 - my));
        var d = n.Select(D).OrderBy(x => x).ToList();
        double p90 = d[(int)(d.Count * 0.9)];
        if (p90 <= 0) return new();
        var u = n.Where(x => D(x) > p90 * 15).ToList();
        return u.Count > 0 && u.Count <= n.Count * 0.05 + 1 ? u.Select(KutuYeri).ToList() : new();
    }
}

/// <summary>Bir ders adımında yeni çizilen nesnenin ölçüleri.</summary>
public sealed record Sekil(string Tur, string Katman, double Uzunluk = 0, double En = 0, double Boy = 0, double Yaricap = 0, bool Dikdortgen = false, double DisCap = 0);

/// <summary>Ders adımının istenen ölçüde yapılıp yapılmadığını denetler.</summary>
public static class DersKontrol
{
    static string S(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.GetCultureInfo("tr-TR"));
    static bool Esit(double a, double b) => Math.Abs(a - b) <= Math.Max(0.01, Math.Abs(b) * 0.002);

    /// <summary>
    /// Uygunsa null, değilse ne yanlış olduğunu söyleyen Türkçe metin döndürür. Şartlar ";" ile ayrılır:
    /// "dikdörtgen 25 50; katman KOLON", "çizgi 500", "çember 50", "halka 1.6", "tarama", "ölçü", "yazı", "blok", "adet 5", "katmanvar AKS KOLON".
    /// </summary>
    public static string? Bak(string kosul, IReadOnlyList<Sekil> yeni, Func<string, bool> katmanVar)
    {
        if (kosul.Length == 0) return null;
        var uyan = yeni.ToList();
        foreach (var ham in kosul.Split(';'))
        {
            var p = ham.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0) continue;
            double A(int i) => double.Parse(p[i], CultureInfo.InvariantCulture);
            switch (p[0])
            {
                case "katmanvar":
                    var eksik = p.Skip(1).Where(x => !katmanVar(x)).ToList();
                    if (eksik.Count > 0) return "Eksik katman: " + string.Join(", ", eksik) + ". Katman penceresinde New Layer ile ekle.";
                    break;
                case "adet":
                    if (yeni.Count < A(1)) return $"{yeni.Count} tane oluştu, en az {p[1]} tane gerekiyor. Kalanları da ekle.";
                    break;
                case "katman":
                    if (uyan.All(x => !x.Katman.Equals(p[1], StringComparison.OrdinalIgnoreCase)))
                        return $"Bu nesne {uyan[0].Katman} katmanında oluştu; {p[1]} katmanında olmalı. Nesneyi seçip Home sekmesindeki katman listesinden {p[1]} seç.";
                    break;
                case "dikdörtgen":
                    var d = uyan.Where(x => x.Dikdortgen).ToList();
                    if (d.Count == 0) return "Dikdörtgen oluşmadı.";
                    if (p.Length > 2)
                    {
                        var e = d.Where(x => Esit(x.En, A(1)) && Esit(x.Boy, A(2)) || Esit(x.En, A(2)) && Esit(x.Boy, A(1))).ToList();
                        if (e.Count == 0) return $"Dikdörtgenin {S(d[^1].En)} x {S(d[^1].Boy)} oldu; {p[1]} x {p[2]} olmalı. Ctrl+Z ile geri al, köşeyi {p[1]},{p[2]} yazarak ver.";
                        d = e;
                    }
                    uyan = d; break;
                case "çizgi":
                    var c = uyan.Where(x => x.Tur is "LINE" or "LWPOLYLINE").ToList();
                    if (c.Count == 0) return "Çizgi oluşmadı.";
                    if (p.Length > 1)
                    {
                        var e = c.Where(x => Esit(x.Uzunluk, A(1))).ToList();
                        if (e.Count == 0) return $"Çizginin boyu {S(c[^1].Uzunluk)} oldu; {p[1]} olmalı. Ctrl+Z ile geri al, yönü gösterip {p[1]} yaz.";
                        c = e;
                    }
                    uyan = c; break;
                case "çember":
                    var r = uyan.Where(x => x.Tur == "CIRCLE").ToList();
                    if (r.Count == 0) return "Çember oluşmadı.";
                    if (p.Length > 1 && !r.Any(x => Esit(x.Yaricap, A(1)))) return $"Yarıçap {S(r[^1].Yaricap)} oldu; {p[1]} olmalı. Ctrl+Z ile geri al ve yeniden dene.";
                    uyan = r; break;
                case "halka":
                    var h = uyan.Where(x => x.DisCap > 0).ToList();
                    if (h.Count == 0) return "Dolu daire oluşmadı.";
                    if (!h.Any(x => Esit(x.DisCap, A(1)))) return $"Dış çap {S(h[^1].DisCap)} oldu; {p[1]} olmalı. Ctrl+Z ile geri al, dış çapa {p[1]} yaz.";
                    uyan = h; break;
                case "tarama": uyan = uyan.Where(x => x.Tur == "HATCH").ToList(); if (uyan.Count == 0) return "Tarama oluşmadı. Alanın içine tıkladıktan sonra Enter'a bas."; break;
                case "ölçü": uyan = uyan.Where(x => x.Tur.Contains("DIMENSION")).ToList(); if (uyan.Count == 0) return "Ölçü oluşmadı."; break;
                case "yazı": uyan = uyan.Where(x => x.Tur is "TEXT" or "MTEXT" or "MULTILEADER").ToList(); if (uyan.Count == 0) return "Yazı oluşmadı."; break;
                case "blok": uyan = uyan.Where(x => x.Tur == "INSERT").ToList(); if (uyan.Count == 0) return "Blok oluşmadı."; break;
            }
        }
        return null;
    }
}
