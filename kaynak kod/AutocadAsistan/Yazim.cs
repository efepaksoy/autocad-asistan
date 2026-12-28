using System.Text;
using System.Text.RegularExpressions;

namespace AutocadAsistan;

public sealed record Duzeltme(string Yazilan, string Anlasilan);

/// <summary>Sorunun düzeltilmiş hali, yapılan düzeltmeler ve hiç tanınmayan kelimeler.</summary>
public sealed record Yorum(string Metin, IReadOnlyList<Duzeltme> Duzeltmeler, IReadOnlyList<string> Bilinmeyen);

/// <summary>
/// Yazım düzeltici. Bilgi bankasındaki kelimeleri Türkçe ekleriyle çoğaltıp bir sözlük kurar;
/// tanımadığı her kelimeyi klavye ve yazım alışkanlıklarına göre ağırlıklandırılmış bir uzaklıkla en yakınına çevirir.
/// </summary>
public sealed class Yazim
{
    sealed class Kelime { public required string Yazi; public required string Sade; public double Siklik; }

    readonly Dictionary<string, Kelime> _sozluk = new(StringComparer.Ordinal);
    readonly Dictionary<int, List<Kelime>> _boya = new();
    readonly HashSet<string> _dokunma = new(StringComparer.Ordinal);   // düzeltilmeyecek kelimeler
    readonly HashSet<string> _gercek = new(StringComparer.Ordinal);    // çizimle ilgisiz ama gerçek kelimeler

    readonly Func<string, bool> _kokBilinir;                           // "ofsetlemek" → ofset

    // Günlük dilde sık geçen ama çizimle ilgisi olmayan kelimeler: bunlar yazım hatası değildir
    const string Gunluk =
        "abi abla acı acil acele ada adam adım adres ağaç ağır ağız ağustos ahşap aile akşam akıl alışveriş allah altı altın ama amaç an anahtar ancak anlam anlamadım anlat anne ara araba aralık aramak arkadaş arka artık asıl asker aslan aşk at ateş atölye ay ayak ayna ayrıca az " +
        "baba bacak bahçe bakan bakar balık banka banyo barış basit baş başarı başka baskı bayram bazen bazı bebek bekle belki belli ben beni benim benzer beyaz bilgi bilgisayar bilim bilmiyorum bin bina bir biraz birden biri birkaç birlikte birşey bitki bitti bizim boş boya böyle bugün buna burada buraya burası burun bütün büyük " +
        "cadde cam can cevap ceza ciddi cuma cumartesi cumhuriyet çaba çabuk çalışma çalışan çanta çarşamba çay çevre çiçek çocuk çorba çünkü dağ dakika dayanım dede defa değer değil deniz deprem ders devam devlet dış diğer dikkat dil diş doğa doğru doktor dolap dolar domates dost dönem dört dün dünya durum düğün düşünce " +
        "eczane eğer ekim ekmek ekonomi el elbise elektrik elma emek emin en enerji eski eş eşya et ev evet eylül eylem fakat falan fark farklı fikir film fiyat futbol galiba gazete gece geç geçen gelecek gelen genç genel gerçek geri giriş gitmek git giden göl gömlek gönül görev göz gözlük gram güç gül gün güneş güney güzel " +
        "haber hafta hak halk hal hangi harika hasta hastane hata hava hayat hayır hayvan hazır hazırlamak hediye hem henüz hep hepsi her herhangi herkes heyecan hız hızlı hiç hikaye hoca hoş hukuk iç için içki içmek ihtiyaç iki ilaç ile ileri ilgi ilk iman inan ince indir insan internet isim iş işte istanbul iyi izin izle " +
        "kaç kaçta kadar kadın kafa kağıt kahvaltı kahve kalem kalp kan kapalı kar kara karar kardeş kari karşı kart kasım kat kaya kaza kazan kedi kelime kemik kendi kent kere keyif kırk kırmızı kış kısa kız kim kimse kira kişi kitap koca kol kola kolay konu konuşmak korku koşmak köpek köy kötü kule kullanıcı kum kural kurban kuş kuzey küçük kültür " +
        "lira lise maaş maç maçı maalesef mahalle makarna makine mart masa matematik mavi mayıs mehmet memur merak merhaba meslek metal mevsim meyve mide millet milli misafir mutfak mutlu müdür mühendis mühendislik müzik nasılsın neden nefes nehir niçin niye nisan numara ocak oda oğlan oğul okul okumak olabilir on ondan onlar orada oraya orman ortak oruç otel otobüs oyun oynamak " +
        "ödev öğle öğrenci öğretmen ölüm önce önemli örnek örneğin öyle özel özgür para parti pazar pazartesi pek pencere perşembe peki peynir pilav pizza polis proje rahat rakam reis renkli resmi roman ruh rüya rüzgar saat sabah saç sadece sağ sağlık sahip sakin salı sanat sanki saray savaş sayfa saygı selam sen sene senin serbest ses sevgi sevgili sevgilimle kavga sevmek " +
        "sıcak sıfır sıkıntı sınav sınıf sinema siyah siz soğuk sokak sol son sonra sonuç sor soru sorun sosyal spor su suç süre süt şarkı şehir şeker şimdi şirket şişe şöyle şu şubat şunlar takım taksi tam tamam tane tarih tarif tarifi taş tatil tatlı tavuk taze tek telefon televizyon temel temiz tepe ters toprak top toplam toplantı tren tuz türk türkçe türkiye " +
        "ucuz ufak uçak uyku uzak uzman uzun ücret ülke üniversite ürün üst üzgün vakit vallahi vapur vergi veri vücut ya yağ yağmur yaka yakın yalan yalnız yan yani yanlış yardım yarın yarım yaş yaşam yavaş yaz yazar yazı yedi yemek yeni yeşil yetenek yıl yine yok yol yolcu yorgun yorum yukarı yumurta yurt yüksek yürümek yüz yüzde yüzük zaman zaten zayıf zengin ziyaret zor " +
        "ısınmak ısınıyor soğumak pişirmek pişirsem üşümek uyumak şarj python java excel word windows google youtube instagram whatsapp chatgpt claude galatasaray fenerbahçe beşiktaş statik betonarme beton hesap hesabı deprem yönetmelik öğretir misin teşekkür teşekkürler sağol kaçak nolur napıyorsun naber";

    // Ünlü uyumuyla çekimlenecek eylemler
    const string Eylemler =
        "çizmek kesmek kırpmak budamak silmek kaldırmak uzatmak kısaltmak taşımak kaydırmak döndürmek çevirmek kopyalamak çoğaltmak büyütmek küçültmek orantılamak ölçeklemek ölçeklendirmek aynalamak birleştirmek bağlamak ayırmak bölmek patlatmak parçalamak " +
        "yuvarlatmak yuvarlamak ötelemek hizalamak gizlemek kilitlemek değiştirmek düzenlemek ölçmek hesaplamak saymak seçmek yazdırmak doldurmak taramak boyamak renklendirmek esnetmek dizmek gruplamak kaydetmek yakalamak temizlemek kalınlaştırmak inceltmek koparmak " +
        "ortalamak göndermek yaslamak dağıtmak düzeltmek açmak kapatmak eklemek koymak almak yazmak bulmak göstermek görmek görünmek oluşturmak yapmak kullanmak istemek vermek girmek çıkarmak bırakmak değmek yapışmak ayarlamak yerleştirmek bastırmak basmak aktarmak " +
        "düşürmek azaltmak artırmak çekmek dönüştürmek düşmek gitmek gelmek olmak kalmak durmak durdurmak çalışmak çalıştırmak denemek sormak bilmek anlamak çıkmak inmek başlatmak atamak tanımlamak uygulamak sığdırmak sığmak oturtmak oturmak dayamak değdirmek " +
        "sıralamak toplamak tutmak dikmek düzleştirmek ilerlemek ilerletmek atlamak zıplamak titremek yetişmek uymak uydurmak denkleştirmek tamamlamak sürüklemek tıklamak basılmak yazılmak yazmamak bükmek kıvırmak eğmek yatırmak oymak delmek örtmek saklamak paylaşmak izlemek bakmak aramak " +
        "getirmek götürmek ölçülendirmek başlamak bitirmek geçmek dönmek yaklaştırmak uzaklaştırmak yakınlaştırmak yenilemek kurtarmak onarmak bozulmak kaybolmak kasmak donmak öğrenmek işaretlemek hazırlamak indirmek yüklemek çakıştırmak genişletmek daraltmak yükseltmek kırmak birleşmek kapanmak açılmak seçilmek çizilmek kesilmek silinmek";

    // Ekleriyle çoğaltılacak adlar
    const string Adlar =
        "çizgi çember daire dikdörtgen kare üçgen çokgen elips yay eğri nokta köşe kenar uç orta merkez yazı metin font tablo ölçü uzunluk mesafe uzaklık alan çevre açı yarıçap çap boy en kalınlık renk katman blok tarama desen dolgu grup nesne şekil parça kısım fazlalık boşluk aralık " +
        "duvar kolon kiriş kapı pencere oda merdiven basamak döşeme temel perde aks donatı etriye demir kesit plan pafta antet proje kot parsel bina kat paspayı ölçek çıktı kağıt sayfa dosya çizim ekran imleç fare tekerlek menü şerit sekme palet düğme komut satır sütun kısayol klavye " +
        "format biçim yamuk düz eğik dik yatay düşey dikey kalın ince uzun kısa geniş dar sağ sol alt üst iç dış karşı diğer renkli siyah beyaz kırmızı mavi yeşil sarı zemin sıva beton perdeli balkon teras çatı bodrum kaldırım yol bordür masa sandalye ağaç araç otopark asansör tesisat kablo boru " +
        "ızgara simge birim koordinat eksen yüzey katı hacim resim fotoğraf altlık referans harita çerçeve ok not açıklama işaret derece santim metre milimetre özellik ayar arka plan yön kopya simetri paralel polyline line layer hatch layout viewport pdf";

    public Yazim(IEnumerable<string> metinler, IEnumerable<string> bosKelimeler, IEnumerable<string> komutlar, IEnumerable<string> gunluk, Func<string, bool> kokBilinir)
    {
        _kokBilinir = kokBilinir;
        foreach (var m in metinler)
            foreach (Match x in KelimeDeseni.Matches(m)) Ekle(Kucult(x.Groups[1].Value), 1);
        foreach (var e in Eylemler.Split(' ')) foreach (var (f, s) in EylemCekimle(e)) Ekle(f, s);
        foreach (var a in Adlar.Split(' ')) foreach (var (f, s) in AdCekimle(a)) Ekle(f, s);
        foreach (var k in komutlar) if (k.Length >= 3) Ekle(k.ToLowerInvariant(), 2);
        // Boş kelimeler ("istiyorum", "nasıl", "komutu") de düzeltilebilsin; yoksa bozuk halleri anlamlı sanılır
        foreach (var b in bosKelimeler) if (b.Length >= 4) Ekle(BosYazim.GetValueOrDefault(b, b), 6); else _dokunma.Add(b);
        foreach (var g in Gunluk.Split(' ')) { var s = Motor.Sade(g); _dokunma.Add(s); if (s.Length >= 4) foreach (var (f, _) in AdCekimle(g)) _dokunma.Add(Motor.Sade(f)); }
        foreach (var g in gunluk) { var s = Motor.Sade(g); if (!_sozluk.ContainsKey(s)) _gercek.Add(s); }
        foreach (var k in _sozluk.Values)
        {
            if (!_boya.TryGetValue(k.Sade.Length, out var l)) _boya[k.Sade.Length] = l = new();
            l.Add(k);
        }
    }

    static readonly Regex KelimeDeseni = new(@"([\p{L}]+)('\p{L}+)?", RegexOptions.CultureInvariant);

    static readonly Dictionary<string, string> BosYazim = new()
    {
        ["nasil"] = "nasıl", ["lazim"] = "lazım", ["lutfen"] = "lütfen", ["soyle"] = "söyle", ["secili"] = "seçili", ["sectigim"] = "seçtiğim", ["istedigim"] = "istediğim", ["goster"] = "göster",
        ["yapacagim"] = "yapacağım", ["kullanacagim"] = "kullanacağım", ["icinde"] = "içinde", ["yapmaliyim"] = "yapmalıyım", ["kullanmaliyim"] = "kullanmalıyım",
    };

    static string Kucult(string s) => s.Replace('I', 'ı').Replace('İ', 'i').ToLowerInvariant();

    void Ekle(string yazi, double siklik)
    {
        var s = Motor.Sade(yazi);
        if (s.Length < 2) return;
        if (_sozluk.TryGetValue(s, out var k)) { k.Siklik += siklik; return; }
        _sozluk[s] = new Kelime { Yazi = yazi, Sade = s, Siklik = siklik };
    }

    // ---------- Çekim ----------

    static char SonUnlu(string s) { for (int i = s.Length - 1; i >= 0; i--) if ("aıoueiöü".Contains(s[i])) return s[i]; return 'e'; }
    static bool UnluBiter(string s) => "aıoueiöü".Contains(s[^1]);
    static string Dar(string s) => SonUnlu(s) switch { 'a' or 'ı' => "ı", 'o' or 'u' => "u", 'e' or 'i' => "i", _ => "ü" };
    static string Genis(string s) => "aıou".Contains(SonUnlu(s)) ? "a" : "e";
    static bool Sert(string s) => "fstkçşhp".Contains(s[^1]);

    static IEnumerable<(string, double)> EylemCekimle(string mastar)
    {
        var g = mastar[..^3]; var a = Genis(g); bool u = UnluBiter(g); var y = u ? "y" : ""; var i = Dar(g);
        // -yor öncesinde son a/e daralır: temizle → temizliyor
        var dar = u && g[^1] is 'a' or 'e' ? g[..^1] + (g.Length > 1 ? Dar(g[..^1]) : "i") : u ? g : g + i;
        var yumusak = g is "git" or "et" ? g[..^1] + "d" : g.EndsWith("kaydet") ? g[..^1] + "d" : g;
        if (yumusak != g) dar = yumusak + i;
        var k = u ? g : yumusak;
        var t = Sert(g) ? "t" : "d";
        yield return (mastar, 4);
        yield return (g, 2);
        foreach (var e in new[] { "um", "", "uz", "sun" }) yield return (dar + "yor" + e, e == "um" ? 4 : 2);
        yield return (g + "m" + a, 2); yield return (g + "m" + a + "y" + (a == "a" ? "ı" : "i"), 2); yield return (g + "m" + a + "m", 3); yield return (g + "m" + a + "s" + (a == "a" ? "ı" : "i"), 1);
        yield return (k + y + a + (a == "a" ? "yım" : "yim"), 2);
        yield return (k + y + a + (a == "a" ? "cak" : "cek"), 1); yield return (k + y + a + (a == "a" ? "cağım" : "ceğim"), 3);
        yield return (k + y + a + "r" + a + "k", 1);
        // konuşma dili: yazıcam, silcem, hesaplıcam, istiyom, yapıyoz
        yield return ((u ? g[..^1] + Dar(g[..^1].Length > 0 ? g[..^1] : g) : k + i) + "c" + a + "m", 2); yield return (g + "c" + a + "m", 1); yield return (g + "ic" + a + "m", 1); if (u) yield return (g + "yc" + a + "m", 1);
        yield return (dar + "yom", 1); yield return (dar + "yoz", 1); yield return (dar + "yon", 1);
        yield return (g + t + i, 1); yield return (g + t + i + "m", 2); yield return (g + t + i + "k", 1);
        yield return (k + y + a + "bil" + "irim", 3); yield return (k + y + a + "bilir", 1);
        foreach (var e in u ? new[] { "r" } : new[] { a + "r", i + "r" }) { yield return (k + e, 1); yield return (k + e + Dar(k + e) + "m", 2); yield return (k + e + Dar(k + e) + "z", 1); }
        yield return (k + y + i + "p", 2); yield return (k + y + i + "nc" + a, 1); yield return (g + "s" + a, 1); yield return (g + "s" + a + "m", 1);
        yield return (g + "m" + a + "l" + (a == "a" ? "ıyım" : "iyim"), 2); yield return (g + "m" + a + "k", 4);
        yield return (g + "m" + i + "yor", 3); yield return (g + "m" + i + "yorum", 2); yield return (k + y + a + "m" + (a == "a" ? "ı" : "i") + "yorum", 3);
        yield return (g + "m" + i + "ş", 1);
        var ed = g.EndsWith('l') || u ? (u ? g + "n" : g + i + "n") : g + i + "l"; var ei = Dar(ed);
        yield return (ed + ei + "r", 3); yield return (ed + ei + "yor", 2); yield return (ed + "m" + ei + "yor", 2); yield return (ed + "m" + Genis(ed) + "z", 1);
    }

    static IEnumerable<(string, double)> AdCekimle(string ad)
    {
        yield return (ad, 4);
        if (ad.Length < 3) yield break;
        var i = Dar(ad); var a = Genis(ad); bool u = UnluBiter(ad); var n = u ? "n" : ""; var y = u ? "y" : ""; var s = u ? "s" : "";
        var k = ad.Length > 3 || ad is "çap" ? ad[^1] switch { 'k' when ad.Length > 3 && !ad.EndsWith("nk") => ad[..^1] + "ğ", 'p' => ad[..^1] + "b", 'ç' => ad[..^1] + "c", _ => ad } : ad;
        if (ad is "blok") k = "bloğ"; if (ad is "renk") k = "reng";
        var d = Sert(ad) ? "t" : "d";
        yield return (k + y + i, 3); yield return (k + n + i + "n", 2); yield return (k + y + a, 2); yield return (ad + d + a, 1); yield return (ad + d + a + "n", 1);
        yield return (k + s + i, 2); yield return (k + s + i + "n" + i, 2); yield return (k + s + i + "n" + a, 1); yield return (k + s + i + "n" + i + "n", 1); yield return (k + s + i + "nd" + a, 1);
        yield return (u ? ad + "m" : k + i + "m", 1); yield return ((u ? ad + "m" : k + i + "m") + i, 1);
        yield return (ad + "yl" + a, 1); yield return (ad + "l" + a, 1); yield return (ad + "l" + i, 1);
        var c = ad + "l" + a + "r"; var ci = a == "a" ? "ı" : "i";
        yield return (c, 3); yield return (c + ci, 3); yield return (c + ci + "n", 2); yield return (c + a, 1); yield return (c + "d" + a, 1); yield return (c + "d" + a + "n", 1); yield return (c + ci + "n" + ci, 1);
    }

    // ---------- Uzaklık ----------

    static readonly string[] Klavye = { "qwertyuiopgu", "asdfghjklsi", "zxcvbnmoc" };
    static readonly bool[,] Komsu = KomsuKur();
    static bool[,] KomsuKur()
    {
        var k = new bool[128, 128];
        void Bagla(char a, char b) { k[a, b] = k[b, a] = true; }
        for (int r = 0; r < Klavye.Length; r++)
            for (int i = 0; i < Klavye[r].Length; i++)
            {
                if (i > 0) Bagla(Klavye[r][i - 1], Klavye[r][i]);
                if (r > 0) foreach (var j in new[] { i, i + 1 }) if (j < Klavye[r - 1].Length) Bagla(Klavye[r][i], Klavye[r - 1][j]);
            }
        return k;
    }
    static bool Unlu(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u';

    /// <summary>Yazılan (a) ile sözlük kelimesi (b) arasındaki ağırlıklı uzaklık. Sınırı aşarsa sonsuz döner.</summary>
    static double Uzaklik(string a, string b, double sinir)
    {
        int n = a.Length, m = b.Length;
        Span<double> onceki2 = stackalloc double[m + 1], onceki = stackalloc double[m + 1], su = stackalloc double[m + 1];
        for (int j = 1; j <= m; j++) onceki[j] = onceki[j - 1] + EksikBedeli(b, j - 1);
        for (int i = 1; i <= n; i++)
        {
            char x = a[i - 1];
            // Fazladan yazılmış harf: çift basılmışsa ucuz
            double fazla = i > 1 && a[i - 2] == x ? 0.45 : 0.95;
            su[0] = onceki[0] + fazla + 0.3;
            double enAz = su[0];
            for (int j = 1; j <= m; j++)
            {
                char y = b[j - 1];
                double d = x == y ? onceki[j - 1] : onceki[j - 1] + DegisimBedeli(x, y) + (i == 1 && j == 1 ? 0.35 : 0);
                d = Math.Min(d, onceki[j] + fazla);
                d = Math.Min(d, su[j - 1] + EksikBedeli(b, j - 1));
                if (i > 1 && j > 1 && x == b[j - 2] && a[i - 2] == y) d = Math.Min(d, onceki2[j - 2] + 0.7);
                su[j] = d;
                if (d < enAz) enAz = d;
            }
            if (enAz > sinir) return double.PositiveInfinity;
            onceki.CopyTo(onceki2); su.CopyTo(onceki);
        }
        return onceki[m];
    }

    static double EksikBedeli(string b, int j) => j == 0 ? 1.2 : Unlu(b[j]) ? 0.55 : b[j - 1] == b[j] ? 0.4 : b[j] is 'g' or 'y' or 'h' ? 0.75 : 0.9;

    static double DegisimBedeli(char x, char y)
    {
        if (x < 128 && y < 128 && Komsu[x, y]) return 0.65;
        if (Unlu(x) && Unlu(y)) return 0.6;
        // Sesi benzeyenler: d-t, b-p, c-j, g-k, v-w, z-s
        return (x, y) is ('d', 't') or ('t', 'd') or ('b', 'p') or ('p', 'b') or ('c', 'j') or ('j', 'c') or ('g', 'k') or ('k', 'g') or ('v', 'w') or ('w', 'v') or ('z', 's') or ('s', 'z') or ('q', 'k') or ('k', 'q') ? 0.55 : 1;
    }

    static double Sinir(int boy) => boy switch { <= 2 => 0, 3 => 0.65, 4 => 1.0, 5 => 1.35, 6 => 1.6, 7 => 1.9, 8 or 9 => 2.2, _ => 2.7 };

    // ---------- Düzeltme ----------

    public bool Taniyor(string sade) => sade.Length < 3 || _sozluk.ContainsKey(sade) || _dokunma.Contains(sade) || !_gercek.Contains(sade) && _kokBilinir(sade);

    /// <summary>"akşam", "yemek" gibi sıradan bir günlük kelime mi?</summary>
    public bool Siradan(string sade) => sade.Length >= 4 && _dokunma.Contains(sade) && !_sozluk.ContainsKey(sade);

    /// <summary>Çizimle ilgisi olmayan ama çok sıradan da olmayan kelime; kullanıcı öğretirse bir karta bağlanabilir.</summary>
    public bool Ogrenilebilir(string sade) => _gercek.Contains(sade) && !_dokunma.Contains(sade);

    /// <summary>Kullanıcının kendi kelimesi: artık hata sayılmaz, bozuk yazılırsa da bulunur.</summary>
    public void Ogren(string sade)
    {
        _gercek.Remove(sade); _dokunma.Remove(sade);
        if (sade.Length < 3 || _sozluk.ContainsKey(sade)) return;
        var k = new Kelime { Yazi = sade, Sade = sade, Siklik = 3 };
        _sozluk[sade] = k;
        if (!_boya.TryGetValue(sade.Length, out var l)) _boya[sade.Length] = l = new();
        l.Add(k);
    }

    /// <summary>Çizimle ilgisi olmayan gerçek bir Türkçe kelime mi?</summary>
    public bool Yabanci(string sade) => !_sozluk.ContainsKey(sade) && (_gercek.Contains(sade) || _dokunma.Contains(sade));

    /// <summary>Tanınmayan kelime için en iyi adaylar (en yakından uzağa).</summary>
    List<(Kelime k, double p)> Adaylar(string t, int adet)
    {
        double sinir = Sinir(t.Length);
        var l = new List<(Kelime k, double p)>();
        if (sinir <= 0) return l;
        for (int boy = Math.Max(2, t.Length - 3); boy <= t.Length + 4; boy++)
        {
            if (!_boya.TryGetValue(boy, out var ks)) continue;
            foreach (var k in ks)
            {
                double d = Uzaklik(t, k.Sade, sinir);
                if (d > sinir) continue;
                l.Add((k, d - 0.09 * Math.Log(1 + k.Siklik)));
            }
        }
        return l.OrderBy(x => x.p).Take(adet).ToList();
    }

    /// <summary>Bitişik yazılmış kelimeleri ayırır: "cizgiyikesmek" → "cizgiyi kesmek".</summary>
    List<Kelime>? Ayir(string t)
    {
        if (t.Length < 6) return null;
        int n = t.Length;
        var en = new double[n + 1]; var nereden = new (int, Kelime)[n + 1];
        Array.Fill(en, double.PositiveInfinity); en[0] = 0;
        for (int i = 0; i < n; i++)
        {
            if (double.IsInfinity(en[i])) continue;
            for (int j = i + 2; j <= n; j++)
            {
                var p = t[i..j];
                Kelime? k = p.Length >= 3 ? _sozluk.GetValueOrDefault(p) : null;
                if (k == null && p.Length <= 3 && _dokunma.Contains(p)) k = new Kelime { Yazi = p, Sade = p };
                if (k == null) continue;
                double b = en[i] + (p.Length <= 2 ? 2.4 : p.Length == 3 ? 1.9 : 1) - 0.02 * Math.Min(k.Siklik, 10);
                if (b < en[j]) { en[j] = b; nereden[j] = (i, k); }
            }
        }
        if (double.IsInfinity(en[n]) || en[n] > 1.6 + n * 0.22) return null;
        var l = new List<Kelime>();
        for (int j = n; j > 0; j = nereden[j].Item1) l.Insert(0, nereden[j].Item2);
        return l.Count > 1 && l.Any(x => x.Sade.Length >= 4) ? l : null;
    }

    /// <summary>
    /// Soruyu olası düzeltilmiş hallerine çevirir. Birden çok aday varsa hangisinin anlamlı olduğuna
    /// arama motoru karar verir; bu yüzden en çok birkaç seçenek döner.
    /// </summary>
    public List<(Yorum yorum, double bedel)> Yorumla(string soru, int enCok = 10)
    {
        var parcalar = KelimeDeseni.Matches(soru).ToList();
        var secenek = new List<List<(string yeni, double bedel)>>();
        var bilinmeyen = new List<string>();
        for (int i = 0; i < parcalar.Count; i++)
        {
            var ham = parcalar[i].Groups[1].Value; var s = Motor.Sade(ham);
            // Boşlukla bölünmüş kelime: "dik dörtgen", "poly line"
            if (i + 1 < parcalar.Count && soru[(parcalar[i].Index + parcalar[i].Length)..parcalar[i + 1].Index] == " ")
            {
                var s2 = Motor.Sade(parcalar[i + 1].Groups[1].Value);
                if (s.Length + s2.Length >= 7 && !(_sozluk.ContainsKey(s) && _sozluk.ContainsKey(s2)) && _sozluk.TryGetValue(s + s2, out var bir))
                {
                    secenek.Add(new() { (bir.Yazi, 0.1) }); secenek.Add(new() { ("", 0) }); i++; continue;
                }
            }
            if (Taniyor(s) || parcalar[i].Index > 0 && char.IsDigit(soru[parcalar[i].Index - 1]))
            {
                // Yalnızca kökünden tanındıysa ("cizgyi") çok yakın doğru yazımı varsa onu yaz
                var yakin = s.Length >= 5 && !_sozluk.ContainsKey(s) && !_dokunma.Contains(s) ? Adaylar(s, 1).Where(x => x.p < 0.55).ToList() : new();
                secenek.Add(yakin.Count > 0 ? new() { (yakin[0].k.Yazi, Math.Max(0.05, yakin[0].p)), (ham, 0.3) } : new() { (ham, 0) });
                continue;
            }
            var l = new List<(string, double)>();
            if (_gercek.Contains(s))
            {
                // Gerçek bir kelime; yalnızca tek küçük farkla bir çizim kelimesine dönüşüyorsa onu da seçenek say ("kez" ~ "kes")
                l.Add((ham, 0));
                foreach (var (k, p) in Adaylar(s, 2)) if (p < 0.65) l.Add((k.Yazi, 3.5 + Math.Max(0, p)));
                secenek.Add(l); continue;
            }
            if (Ayir(s) is { } ayri) l.Add((string.Join(' ', ayri.Select(x => x.Yazi)), 0.25));
            foreach (var (k, p) in Adaylar(s, 4)) l.Add((k.Yazi, Math.Max(0.05, p)));
            if (l.Count == 0 && s.Length >= 8 && BulanikAyir(s) is { } b) l.Add(b);
            if (l.Count == 0) { bilinmeyen.Add(ham); l.Add((ham, 0)); }
            else l = l.OrderBy(x => x.Item2).Take(3).Append((ham, 0.8)).ToList();   // düzeltmek anlamı bozuyorsa olduğu gibi bırak
            secenek.Add(l);
        }
        // Seçenekleri birleştir; her adımda en ucuzları tut
        var yollar = new List<(List<string> k, double b)> { (new(), 0) };
        foreach (var s in secenek)
            yollar = yollar.SelectMany(y => s.Select(x => (new List<string>(y.k) { x.yeni }, y.b + x.bedel))).OrderBy(x => x.Item2).Take(enCok).ToList();
        return yollar.Select(y => (Kur(soru, parcalar, y.k, bilinmeyen), y.b)).ToList();
    }

    // Hem bitişik hem hatalı: "cizgyikesmek"
    (string, double)? BulanikAyir(string s)
    {
        (string, double)? en = null; double enP = 2.2;
        for (int i = 3; i <= s.Length - 3; i++)
        {
            string a = s[..i], b = s[i..];
            var x = Tek(a); if (x == null || x.Value.p >= enP) continue;
            var y = Tek(b); if (y == null) continue;
            double p = x.Value.p + y.Value.p + 0.4;
            if (p < enP) { enP = p; en = (x.Value.k + " " + y.Value.k, p); }
        }
        return en;
        (string k, double p)? Tek(string t)
        {
            if (_sozluk.TryGetValue(t, out var k)) return (k.Yazi, 0);
            if (t.Length < 4) return null;
            var a = Adaylar(t, 1);
            return a.Count > 0 ? (a[0].k.Yazi, Math.Max(0.05, a[0].p)) : null;
        }
    }

    static Yorum Kur(string soru, List<Match> parcalar, List<string> yeni, List<string> bilinmeyen)
    {
        var sb = new StringBuilder(); var d = new List<Duzeltme>(); int son = 0;
        for (int i = 0; i < parcalar.Count; i++)
        {
            var g = parcalar[i].Groups[1]; var ham = g.Value;
            sb.Append(soru, son, g.Index - son);
            son = g.Index + g.Length;
            if (yeni[i].Length == 0) { if (sb.Length > 0 && sb[^1] == ' ') sb.Length--; continue; }
            sb.Append(yeni[i]);
            if (Motor.Sade(yeni[i]) != Motor.Sade(ham)) d.Add(new Duzeltme(i + 1 < yeni.Count && yeni[i + 1].Length == 0 ? ham + " " + parcalar[i + 1].Value : ham, yeni[i]));
        }
        sb.Append(soru, son, soru.Length - son);
        return new Yorum(sb.ToString(), d, bilinmeyen);
    }
}
