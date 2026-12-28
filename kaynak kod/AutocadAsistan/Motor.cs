using System.Text;
using System.Text.RegularExpressions;

namespace AutocadAsistan;

public sealed record Sonuc(Kart Kart, double Puan);

/// <summary>
/// Türkçe soruları çevrimdışı yanıtlayan arama motoru. Ekleri ayırır, yazım hatasını tolere eder,
/// örnek sorularla karşılaştırır ve seçili nesnenin türünü hesaba katar.
/// </summary>
public sealed class Motor
{
    public const double IyiPuan = 0.42, AltSinir = 0.24;

    // Ek ayırıcının yanlış köke indirdiği kelimeler: "kalın", "kalıp" ve "kaldır" aynı şey değildir.
    // Öteki listeler kurulurken kullanıldığı için en üstte durmalı.
    static readonly (string bas, string kok)[] AyriKok =
    {
        ("kalin", "kalinlik"), ("kalip", "kalib"), ("kalib", "kalib"), ("kaldirim", "yolkenari"), ("kaldir", "kaldirmak"), ("hacim", "hacim"), ("hacm", "hacim"), ("bicim", "bicim"), ("silindir", "silindir"), ("katman", "katm"),
    };

    static readonly Regex LeEki = new(@"^(\w{4,}?)l[ae]\w*$", RegexOptions.CultureInvariant);
    static readonly Regex UcBoyut = new(@"\b(3|uc)\s*(boyut\w*|b|d)\b", RegexOptions.CultureInvariant);

    static readonly Regex Olumsuz = new(@"([ae]mi|mi|mu)yor(um|uz|lar)?$|^(olmuyor|calismiyor)", RegexOptions.CultureInvariant);
    static readonly Regex MetreKare = new(@"\bmetre kare", RegexOptions.CultureInvariant);
    static readonly Regex YokEt = new(@"\byok (et|ed)\w*", RegexOptions.CultureInvariant);
    static readonly Regex YokOl = new(@"\byok ol\w*", RegexOptions.CultureInvariant);

    // Anlam taşımayan kelimeler (sadeleştirilmiş yazımla)
    static readonly HashSet<string> Bos = Kume(
        "bu su o ben sen biz bir ve ile icin hangi hangisi komut komutu komutunu komutla komutlar komutlari kullan kullanayim kullanmaliyim kullanmam " +
        "kullanirim kullaniyoruz kullanilir kullaniyorum kullanabilirim kullanacagim nasil istiyorum istiyom istedigim isterim istersem istiyoruz ister iste ne nedir neler mi mu miyim nelerdir lazim gerek gerekiyor gerekir " +
        "yap yapmak yapmam yapayim yaparim yapabilirim yapacagim yapmaliyim yapilir yapiliyor yapiyoruz yapmayi et etmek ederim edebilirim edecegim ediyorum edilir acaba lutfen autocad autocadde autocadda autocadte autocadin autocade " +
        "var yok de da ki ama sonra daha cok en gibi olan olarak olsun olur oluyor ise bana benim bunu sunu onu bunun sunun bunlari sey seyi seyler program uygulama uygulamada " +
        "yarar yariyor yaramak ise demek anlami biri baska bi ya hani nolur olacak nasi nerden nereden nerede icinde uzere seklinde istemiyorum verir misin misiniz secili sectigim secilen secilmis secmis sectim icindeki ustundeki al almak alirim aliriz alabilirim alinir aliyorum alayim almam koymak koyarim atmak atarim atilir atiyorum atacagim atayim neresi neresinde npicam napicam soyle goster gosterir verebilir musun");

    static readonly HashSet<string> SecimSozu = Kume("secili sectigim secilen secmis sectim secilmis bunu su sunu");

    static readonly string[] Ekler = Kume(
        "mek mak meyi mayi mesi masi me ma iyorum uyorum iyor uyor yorum iyoruz uyoruz yoruz ecek acak ecegim acagim eyim ayim elim alim ebilirim abilirim ebilir abilir " +
        "erim arim irim urum er ar ir ur dim dum tim tum di du ti tu dik duk se sa sem sam ince inca ip up meli mali meliyim maliyim ilir ulur iliyor uluyor iniyor unuyor miyor muyor miyorum muyorum emiyorum amiyorum emiyor amiyor " +
        "lerini larini lerin larin leri lari ler lar sini sunu sinin sunun sin sun yi yu ni nu nin nun in un i u e a ye ya de da den dan te ta ten tan si su im um imi umu ine una inde unda inden undan " +
        "ina inda indan le la yle yla lerde larda lerden lardan lere lara sine suna sinde sunda ken inca li lu dir dur tir tur yim yum mis mus deki daki teki taki ki en an igi ugu digi dugu tigi tugu digim dugum tigim tugum esi asi eyi ayi emek amak ilmek ulmak inmek unmak ilme ulma")
        .OrderByDescending(x => x.Length).ToArray();
    static readonly HashSet<string> EkKumesi = new(Ekler);

    // Aynı anlama gelen kökler tek köke indirilir
    static readonly Dictionary<string, string> EsAnlam = EsAnlamKur(
        "çizgi=line,layn,layn,çizik", "çember=daire,circle,sörkıl,sirkıl,sirkul", "şekil=şekli,şekle,şeklin,şeklini,şekilli", "katman=layer,leyır,leyer,layır,layir,tabaka", "blok=block", "yazı=text,metin,yazi", "tarama=hatch,heç,haç,hac,heçh", "polyline=pline,polilayn,poliline",
        "dikdörtgen=rectangle,rectang", "sil=yoket", "büyüt=irileştir,genişlet", "kopyala=kopya,copy,kopi,klonla", "taşı=move,muv,oynat,götür,ilerlet", "kes=kesip,makasla,biç,doğra,cut", "ölçekle=scale,skeyl,sikeyl,skayl,ölçeklendir,orantıla,oranla,orantılı,orantı,oran", "pafta=layout,leyaut,layaut,leyot",
        "çıktı=baskı,bastır,yazdır,print,plot", "uzunluk=boy,mesafe,uzaklık", "metrekare=m2,m²", "santim=cm,santimetre", "metre=mt", "renk=color", "aynala=mirror,mirör,miror,mirır,simetri,simetrik", "ötele=offset,ofset,opset,paralel",
        "döndür=rotate,roteyt,rotat", "yakınlaş=zoom,yaklaş,yakınlaştır", "fillet=filet,fılet", "stretch=streç,streçh,sitreç", "chamfer=çamfer,şamfer", "array=erey,aray,arey", "viewport=viyuport,vievport,viewpot,vport", "küçült=ufalt,minikleştir,daralt", "fare=mouse,maus,mause,mavs", "görün=gözük", "hata=error,eror", "yuvarla=yumuşat,ovalleştir", "resim=foto,fotoğraf,görsel,image", "seç=select", "patlat=explode,eksplod,explod,eksplot,parçala", "birleştir=join,coin,coyin,kaynaştır,bitiştir", "uzat=extend,ekstend,eksten", "kırp=trim,tirim,tırım,buda,tıraşla,traşla");

    // Yalnızca nesneyi anlatan kökler: yanında bir eylem varsa ağırlıkları düşer.
    // ("bu line ı kesmek istiyorum" sorusunda asıl kelime "kesmek"tir.)
    static readonly HashSet<string> NesneSozu = Kokler(
        "line çizgi polyline pline çember daire circle dikdörtgen rectangle nesne obje şekil çizim yazı text blok block tarama hatch katman layer ölçü yay arc duvar kolon oda resim pdf dosya elips spline kenar parça kısım şey kapı pencere plan proje aks");

    static readonly HashSet<string> ZayifSoz = Kokler("öğrenmek göstermek görünmek gelmek getirmek bulmak bırakmak bozulmak çalışmak hale taraf yan aynı tane");

    static readonly HashSet<string> EylemSozu = Kokler(
        "kesmek kırpmak budamak silmek kaldırmak uzatmak kısaltmak taşımak kaydırmak döndürmek çevirmek kopyalamak çoğaltmak büyütmek küçültmek orantılamak ölçeklemek ölçeklendirmek " +
        "aynalamak birleştirmek bağlamak ayırmak bölmek patlatmak parçalamak yuvarlatmak ötelemek hizalamak gizlemek kilitlemek değiştirmek düzenlemek ölçmek hesaplamak saymak seçmek yazdırmak " +
        "doldurmak taramak boyamak renklendirmek esnetmek dizmek gruplamak kaydetmek yakalamak temizlemek kalınlaştırmak koparmak ortalamak göndermek yaslamak dağıtmak düzeltmek");

    static readonly string KatmanKoku = KokEs("katman"), YazKoku = KokEs("yazmak");

    readonly List<Kayit> _kayitlar = new();
    readonly Dictionary<string, double> _idf = new();
    readonly HashSet<string> _sozluk = new();
    readonly BilgiBankasi _b;
    readonly Yazim _yazim;
    readonly Dictionary<string, Kart> _ogrenilen = new();

    sealed class Kayit
    {
        public required Kart Kart;
        public readonly Dictionary<string, double> Agirlik = new();
        public readonly List<string[]> Sorular = new();
        public readonly List<string[]> Ifadeler = new();
    }

    public Motor(BilgiBankasi b)
    {
        _b = b;
        foreach (var k in b.Kartlar)
        {
            var y = new Kayit { Kart = k };
            void Kat(string metin, double a)
            {
                foreach (var t in Cozumle(metin)) if (!y.Agirlik.TryGetValue(t, out var v) || v < a) y.Agirlik[t] = a;
            }
            Kat(k.Aciklama, 0.35);
            Kat(k.NeZaman, 0.45);
            Kat(k.Ad, 0.8);
            if (k.Kod.Length > 2) Kat(k.Kod, 1.0);
            foreach (var s in k.Sorular) { Kat(s, 0.7); y.Sorular.Add(Cozumle(s).ToArray()); }
            foreach (var a in k.Anahtarlar)
            {
                var c = Cozumle(a).ToArray();
                Kat(a, c.Length == 1 ? 1.0 : 0.75);
                if (c.Length > 1) y.Ifadeler.Add(c);
            }
            if (k.Sorular.Count == 0) y.Sorular.Add(Cozumle(k.Ad).ToArray());
            _kayitlar.Add(y);
        }
        _yazim = new Yazim(
            b.Kartlar.SelectMany(k => k.Sorular.Concat(k.Anahtarlar).Append(k.Ad).Append(k.NeZaman).Append(k.Aciklama)),
            Bos.Concat(SecimSozu).Concat(EsAnlam.Keys), b.Kartlar.Where(k => k.Tur == Tur.Komut).Select(k => k.Kod), BilgiBankasi.GunlukKelimeler(),
            t => EsAnlamBul(t) != null || Kok(t) is { Length: >= 4 } k && k != t && _kayitlar.Any(y => y.Agirlik.TryGetValue(k, out var a) && a >= 0.7));
        var df = new Dictionary<string, int>();
        foreach (var y in _kayitlar)
            foreach (var (t, a) in y.Agirlik)
                if (a >= 0.7) df[t] = df.GetValueOrDefault(t) + 1;
        foreach (var y in _kayitlar) foreach (var t in y.Agirlik.Keys) _sozluk.Add(t);
        foreach (var t in _sozluk) _idf[t] = Math.Log(1 + _kayitlar.Count / (1.0 + df.GetValueOrDefault(t)));
    }

    // ---------- Metin işleme ----------

    public static string Sade(string s)
    {
        s = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(s));   // yarım kalmış emoji Normalize'ı düşürmesin
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Replace("I", "ı").Replace("İ", "i").ToLowerInvariant().Normalize(NormalizationForm.FormC))
            sb.Append(c switch { 'ı' or 'î' => 'i', 'ş' => 's', 'ğ' => 'g', 'ü' or 'û' => 'u', 'ö' => 'o', 'ç' => 'c', 'â' => 'a', '’' or '`' or '´' => '\'', _ => c });
        return sb.ToString();
    }

    static List<string> Kelimeler(string s)
    {
        var l = new List<string>();
        var sb = new StringBuilder();
        s = UcBoyut.Replace(Sade(s), "ucboyut ") + " ";
        s = YokEt.Replace(s, "silmek ");
        s = YokOl.Replace(s, "kayboldu ");
        s = MetreKare.Replace(s, "metrekare");
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsLetterOrDigit(c) || c is '@' or '²' || (c == '/' && i > 0 && i + 1 < s.Length && char.IsDigit(s[i - 1]) && char.IsDigit(s[i + 1]))) { sb.Append(c); continue; }
            if (sb.Length > 0) { l.Add(sb.ToString()); sb.Clear(); }
            if (c == '\'') while (i + 1 < s.Length && char.IsLetter(s[i + 1])) i++;   // line'ı → line
        }
        return l;
    }

    static string Kok(string t)
    {
        for (int tur = 0; tur < 4; tur++)
        {
            bool kesildi = false;
            foreach (var e in Ekler)
            {
                int kalan = t.Length - e.Length;
                if (kalan < (e.Length == 1 ? 4 : 3) || !t.EndsWith(e, StringComparison.Ordinal)) continue;
                if (!t.AsSpan(0, kalan).ContainsAny("aeiou")) continue;
                t = t[..kalan]; kesildi = true; break;
            }
            if (!kesildi) break;
        }
        return t[^1] switch { 'g' => t[..^1] + "k", 'b' => t[..^1] + "p", 'd' => t[..^1] + "t", _ => t };
    }

    static string KokEs(string t)
    {
        if (t.StartsWith("cizim", StringComparison.Ordinal)) return "cizim";   // "çizime" ile "çizmek" karışmasın
        if (t.StartsWith("kesit", StringComparison.Ordinal)) return "kesit";   // "kesiti" ile "kesti" karışmasın
        if (t.StartsWith("olcu", StringComparison.Ordinal) && !t.StartsWith("olcuyor", StringComparison.Ordinal) && !t.StartsWith("olcum", StringComparison.Ordinal) && !t.StartsWith("olcup", StringComparison.Ordinal))
            return "dimolcu";                                                    // ad olan "ölçü" ile "ölçmek" eylemi ayrı şeyler
        foreach (var (bas, kok) in AyriKok) if (t.StartsWith(bas, StringComparison.Ordinal)) return kok;
        return EsAnlamBul(t) ?? Kok(t);
    }

    static string? EsAnlamBul(string t)
    {
        if (EsAnlam.TryGetValue(t, out var e) || EsAnlam.TryGetValue(Kok(t), out e)) return e;
        // Türkçe çekilmiş İngilizce komutlar: "ofsetlemek", "tirimledim"
        return LeEki.Match(t) is { Success: true } m && EsAnlam.TryGetValue(m.Groups[1].Value, out e) ? e : null;
    }

    /// <summary>Metni anlamlı köklere indirger.</summary>
    static IEnumerable<string> Cozumle(string s)
    {
        foreach (var t in Kelimeler(s))
        {
            if (t.Length < 2 && t != "@" || Bos.Contains(t) || t.All(char.IsDigit)) continue;
            yield return KokEs(t);
            if (Olumsuz.IsMatch(t)) yield return "#olmuyor";   // "çizemiyorum" ile "çizmek istiyorum" farklı şeyler
        }
    }

    /// <summary>Soruyu köklere indirger; çizimle ilgisiz kelimeleri, benzer köklerle karışmasın diye işaretler ("akşam" ~ "aks").</summary>
    List<string> SoruyuCozumle(string s)
    {
        var l = new List<string>();
        foreach (var t in Kelimeler(s))
        {
            if (t.Length < 2 && t != "@" || Bos.Contains(t) || t.All(char.IsDigit)) continue;
            var k = KokEs(t);
            l.Add(_yazim.Yabanci(t) && (k.Length <= 3 || !_sozluk.Contains(k) || _yazim.Siradan(t)) ? "~" + t : k);
            if (Olumsuz.IsMatch(t)) l.Add("#olmuyor");
        }
        return l.Distinct().ToList();
    }

    static HashSet<string> Kume(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    static HashSet<string> Kokler(string s) => Kelimeler(s).Select(KokEs).ToHashSet();

    static Dictionary<string, string> EsAnlamKur(params string[] satirlar)
    {
        var d = new Dictionary<string, string>();
        foreach (var s in satirlar)
        {
            var p = s.Split('=');
            var ana = Kok(Sade(p[0]));
            foreach (var x in p[1].Split(',')) { var y = Sade(x); d.TryAdd(y, ana); d.TryAdd(Kok(y), ana); }
        }
        return d;
    }

    static double Benzer(string a, string b)
    {
        if (a == b) return 1;
        var (k, u) = a.Length <= b.Length ? (a, b) : (b, a);
        if (k.Length >= 3 && u.StartsWith(k, StringComparison.Ordinal))
        {
            if (EkKumesi.Contains(u[k.Length..])) return 0.9;
            if (k.Length >= 5) return 0.75;
            if (k.Length == 4) return 0.5;
        }
        if (k.Length >= 5 && Math.Abs(a.Length - b.Length) <= 1 && a[0] == b[0])
        {
            int m = Mesafe(a, b);
            if (m == 1) return 0.7;
            if (m == 2 && k.Length >= 8) return 0.6;
        }
        return 0;
    }

    static int Mesafe(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int f = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + f);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

    // ---------- Arama ----------

    /// <summary>Soru doğrudan bir komut adı, kısayol ya da tuşsa kartını döndürür ("tr nedir", "F8", "trim").</summary>
    Kart? Dogrudan(string soru)
    {
        var tum = Kelimeler(soru);
        var ozel = Sade(soru).Trim().Replace(" ", "").TrimEnd('?', '.', '!');
        if (_b.Kisayollar.TryGetValue(ozel, out var k)) return k;
        if (_b.Komutlar.TryGetValue(ozel, out k)) return k;
        // "ctrl+shift+c ne işe yarar"
        foreach (var p in Sade(soru).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (p.Contains('+') && _b.Kisayollar.TryGetValue(p, out k)) return k;
        var ic = tum.Where(t => !Bos.Contains(t) || t == "o" && tum.Count <= 3).ToList();
        bool tanim = tum.Any(t => t is "nedir" or "komut" or "komutu" or "yarar" or "yariyor" or "kisayolu" or "tusu" or "demek" or "nerede");
        if (ic.Count == 1 || ic.Count == 2 && tanim)
            foreach (var t in ic)
            {
                if (t.Length > 1 && _b.Komutlar.TryGetValue(t, out k)) return k;
                if ((tanim || tum.Count == 1) && _b.Kisayollar.TryGetValue(t, out k)) return k;
            }
        // Yanlış yazılmış komut adı: "trm", "ofset"
        if (ic.Count == 1 && ic[0].Length >= 3 && !_sozluk.Contains(KokEs(ic[0])))
            return _b.Kartlar.FirstOrDefault(x => x.Tur == Tur.Komut && x.Kod.Length >= 4 && Mesafe(ic[0], x.Kod.ToLowerInvariant()) == 1);
        return null;
    }

    /// <summary>Yazım düzeltmeden arar.</summary>
    List<Sonuc> AraDuz(string soru, IReadOnlyCollection<string>? seciliTurler, int adet)
    {
        if (string.IsNullOrWhiteSpace(soru)) return new();
        var q = SoruyuCozumle(soru);
        var dogrudan = Dogrudan(soru);
        if (q.Count == 0 && dogrudan == null) return new();

        bool eylem = q.Any(t => EylemSozu.Contains(t));
        var ag = new Dictionary<string, double>();
        foreach (var t in q)
        {
            double idf = _idf.TryGetValue(t, out var v) ? v : EnYakinIdf(t);
            ag[t] = idf * Onem(t, eylem);
        }
        double toplam = ag.Values.Sum();
        // Kelimelerin çoğu AutoCAD'le ilgili değilse yanıttan emin olma
        double yabanci = ag.Where(x => !_idf.ContainsKey(x.Key) && !_sozluk.Any(s => Benzer(x.Key, s) >= 0.7)).Sum(x => x.Value);
        double guven = toplam > 0 && yabanci / toplam >= 0.4 ? 0.6 : 1;
        var sonuc = new List<Sonuc>();
        foreach (var y in _kayitlar)
        {
            double alan = 0;
            foreach (var t in q)
            {
                double en = 0;
                foreach (var (d, a) in y.Agirlik)
                {
                    double p = a * Benzer(t, d);
                    if (p > en) en = p;
                }
                alan += en * ag[t];
            }
            alan = toplam > 0 ? alan / toplam : 0;
            double soruP = 0;
            foreach (var s in y.Sorular) soruP = Math.Max(soruP, SoruBenzerligi(q, ag, s));
            double ifade = 0;
            foreach (var i in y.Ifadeler)
                if (i.All(x => q.Any(t => Benzer(t, x) >= 0.7))) ifade = Math.Max(ifade, Math.Min(0.14, 0.05 * i.Length));
            double puan = 0.5 * alan + 0.5 * soruP + ifade;
            double katki = seciliTurler is { Count: > 0 } && puan > 0.15 ? SecimKatkisi(y.Kart.Kod, seciliTurler) : 0;
            if (y.Kart.Tur == Tur.KisaKomut && katki < 0.3) puan *= 0.88;
            if (puan > 0.3 && (y.Kart.Grup == "Katman" && q.Contains(KatmanKoku) || y.Kart.Grup == "Blok ve referans" && q.Contains("blok"))) puan += 0.05;
            puan *= (1 + katki) * guven;
            // LAYDEL katmandaki her şeyi siler; soruda katman geçmiyorsa öne çıkarma ("nesne silinmiyor")
            if (y.Kart.Kod == "LAYDEL" && !q.Contains(KatmanKoku)) puan *= 0.6;
            if (y.Kart == dogrudan) puan = Math.Max(puan, 1);
            if (puan >= AltSinir) sonuc.Add(new Sonuc(y.Kart, Math.Min(puan, 1)));
        }
        return sonuc.OrderByDescending(s => s.Puan).Take(adet).ToList();
    }

    public List<Sonuc> Ara(string soru, IReadOnlyCollection<string>? seciliTurler = null, int adet = 5) => Anla(soru, seciliTurler, adet).sonuclar;

    /// <summary>
    /// Soruyu önce yazım düzelticiden geçirir, olası yorumların her birini arar ve en anlamlısını seçer.
    /// </summary>
    public (List<Sonuc> sonuclar, Yorum yorum) Anla(string soru, IReadOnlyCollection<string>? seciliTurler = null, int adet = 5, bool duzelt = true)
    {
        soru = soru.Trim();
        var bos = new Yorum(soru, Array.Empty<Duzeltme>(), Array.Empty<string>());
        if (soru.Length == 0) return (new(), bos);
        // Tam olarak bir komut adı, kısayol ya da tuşsa hiçbir şeyi düzeltme
        // "8Ø16", "S101 30/60" gibi proje yazıları: açıklaması hesaplanır
        if (Donati.Coz(soru) is { } yazi)
        {
            var r = AraDuz(soru, seciliTurler, adet).Where(x => x.Puan >= IyiPuan).ToList();
            // "çizgiyi -1.50 aşağı kaydırmak": asıl istek yazının anlamı değil, bir iş
            var kalan = Donati.Cikar(soru);
            bool anlam = Kelimeler(soru).Any(t => t is "ne" or "nedir" or "demek" || t.StartsWith("oku", StringComparison.Ordinal) || t.StartsWith("anlam", StringComparison.Ordinal));
            if (duzelt && !anlam && SoruyuCozumle(kalan) is var ks && ks.Any(t => EylemSozu.Contains(t) && t is not ("uzunluk" or "kalinlik") && t != YazKoku || ks.Count > 1 && t == "ciz") && Donati.Coz(kalan) == null)
            {
                var (e, ey) = Anla(kalan, seciliTurler, adet);
                if (e.Count > 0 && e[0].Puan >= IyiPuan) { e.Insert(1, new Sonuc(yazi, e[0].Puan)); return (e.Take(adet).ToList(), ey with { Metin = soru }); }
            }
            r.Insert(0, new Sonuc(yazi, 1));
            return (duzelt ? Ogrenilmis(r.Take(adet).ToList(), soru) : r.Take(adet).ToList(), bos);
        }
        if (!duzelt) return (AraDuz(soru, seciliTurler, adet), bos);
        if (Dogrudan(soru) != null) return (Ogrenilmis(AraDuz(soru, seciliTurler, adet), soru), bos);
        (List<Sonuc> s, Yorum y) en = (new(), bos); double enPuan = double.NegativeInfinity;
        foreach (var (y, bedel) in _yazim.Yorumla(soru))
        {
            var r = AraDuz(y.Metin, seciliTurler, adet);
            double p = (r.Count > 0 ? r[0].Puan : 0) - 0.10 * bedel;
            if (p > enPuan) { enPuan = p; en = (r, y); }
        }
        return (Ogrenilmis(en.s, en.y.Metin), en.y);
    }

    // Kullanıcının öğrettiği soru: kendi seçtiği kart ilk sıraya
    List<Sonuc> Ogrenilmis(List<Sonuc> l, string metin)
    {
        if (_ogrenilen.TryGetValue(Imza(metin), out var bilinen)) { l.RemoveAll(x => x.Kart == bilinen); l.Insert(0, new Sonuc(bilinen, 1)); }
        return l;
    }

    /// <summary>
    /// Kullanıcının "aradığım buydu" dediği soruyu öğrenir. Bozuk yazımı değil düzeltilmiş cümleyi saklar;
    /// yalnızca gerçekten yeni olan kelimeleri karta bağlar, böylece bilinen kelimelerin anlamı değişmez.
    /// </summary>
    public void Ogren(string soru, string kartAnahtari)
    {
        var y = _kayitlar.FirstOrDefault(x => x.Kart.Anahtar == kartAnahtari);
        if (y == null) return;
        var yorum = Anla(soru).yorum;
        var imza = Imza(yorum.Metin);
        if (imza.Length == 0) return;
        _ogrenilen[imza] = y.Kart;
        var yeni = yorum.Bilinmeyen.Select(Sade).ToHashSet();
        foreach (var t in Kelimeler(yorum.Metin))
        {
            if (t.Length < 3 || Bos.Contains(t) || !(yeni.Contains(t) || _yazim.Ogrenilebilir(t))) continue;
            var k = KokEs(t);
            _yazim.Ogren(t);
            if (_sozluk.Add(k)) _idf[k] = 4.5;
            y.Agirlik[k] = Math.Max(y.Agirlik.GetValueOrDefault(k), 0.7);
        }
        y.Sorular.Add(Cozumle(yorum.Metin).Distinct().ToArray());
    }

    static string Imza(string soru) => string.Join(' ', Kelimeler(soru).Where(t => !Bos.Contains(t)).Select(KokEs).Distinct().OrderBy(x => x, StringComparer.Ordinal));

    static double Onem(string t, bool eylemVar) =>
        EylemSozu.Contains(t) ? 1.5 : ZayifSoz.Contains(t) ? 0.4 : eylemVar && NesneSozu.Contains(t) ? 0.45 : 1;

    double EnYakinIdf(string t)
    {
        double en = 0;
        foreach (var s in _sozluk) if (Benzer(t, s) >= 0.7) en = Math.Max(en, _idf[s]);
        return en > 0 ? en : 4.5;   // hiç bilinmeyen kelime puanı aşağı çeker
    }

    double SoruBenzerligi(List<string> q, Dictionary<string, double> ag, string[] s)
    {
        if (s.Length == 0) return 0;
        double ortak = 0, tq = 0, ts = 0;
        foreach (var t in q)
        {
            double en = 0;
            foreach (var x in s) en = Math.Max(en, Benzer(t, x));
            ortak += en * ag[t]; tq += ag[t];
        }
        double geri = 0;
        bool eylem = s.Any(EylemSozu.Contains);
        foreach (var x in s)
        {
            double i = _idf.GetValueOrDefault(x, 2) * Onem(x, eylem);
            double en = 0;
            foreach (var t in q) en = Math.Max(en, Benzer(t, x));
            geri += en * i; ts += i;
        }
        if (tq <= 0 || ts <= 0) return 0;
        double p = ortak / tq, r = geri / ts;
        return p + r <= 0 ? 0 : (1.5 * p * r) / (0.5 * r + p);   // geri çağırmaya biraz daha az önem ver
    }

    // ---------- Seçim bağlamı ----------

    static readonly Dictionary<string, string[]> Oneriler = new()
    {
        ["LINE"] = new[] { "TRIM", "EXTEND", "OFFSET", "FILLET", "LENGTHEN", "DIMALIGNED", "JOIN", "BREAK" },
        ["LWPOLYLINE"] = new[] { "OFFSET", "PEDIT", "EXPLODE", "AREA", "HATCH", "FILLET", "STRETCH" },
        ["CIRCLE"] = new[] { "SCALE", "OFFSET", "DIMDIAMETER", "HATCH", "ARRAYPOLAR", "PROPERTIES" },
        ["ARC"] = new[] { "JOIN", "DIMRADIUS", "DIMARC", "LENGTHEN", "OFFSET" },
        ["TEXT"] = new[] { "TEXTEDIT", "SCALETEXT", "TEXTALIGN", "STYLE", "TXT2MTXT", "MATCHPROP" },
        ["MTEXT"] = new[] { "TEXTEDIT", "SCALETEXT", "STYLE", "MATCHPROP", "EXPLODE" },
        ["INSERT"] = new[] { "BEDIT", "EXPLODE", "COPY", "ROTATE", "BREPLACE", "COUNT", "EATTEDIT" },
        ["HATCH"] = new[] { "HATCHEDIT", "DRAWORDER", "MATCHPROP" },
        ["DIMENSION"] = new[] { "DIMSTYLE", "DIMCONTINUE", "DIMSPACE", "DIMTEDIT", "MATCHPROP" },
        ["3DSOLID"] = new[] { "UNION", "SUBTRACT", "SLICE", "PRESSPULL", "FILLETEDGE" },
        ["MULTILEADER"] = new[] { "MLEADEREDIT", "MLEADERALIGN", "MLEADERSTYLE" },
        ["IMAGE"] = new[] { "SCALE", "CLIP", "DRAWORDER", "ADJUST" },
        ["VIEWPORT"] = new[] { "VPCLIP", "MVIEW", "PROPERTIES" },
        ["SPLINE"] = new[] { "SPLINEDIT", "TRIM", "OFFSET" },
    };
    static readonly string[] GenelOneri = { "MOVE", "COPY", "ROTATE", "SCALE", "MIRROR", "ERASE" };

    // Yalnızca belirli nesnede anlamlı olan komutlar
    static readonly Dictionary<string, string> YalnizTur = new()
    {
        ["SLICE"] = "3DSOLID", ["SUBTRACT"] = "3DSOLID", ["UNION"] = "3DSOLID", ["SOLIDEDIT"] = "3DSOLID", ["FILLETEDGE"] = "3DSOLID",
        ["SURFTRIM"] = "SURFACE", ["SURFEXTEND"] = "SURFACE", ["SURFOFFSET"] = "SURFACE", ["HATCHEDIT"] = "HATCH", ["SCALETEXT"] = "TEXT", ["TEXTEDIT"] = "TEXT",
    };

    static readonly HashSet<string> Duzlemsel = new() { "TRIM", "EXTEND", "BREAK", "BREAKATPOINT", "OFFSET", "LENGTHEN", "JOIN", "PEDIT", "STRETCH" };

    static string Sadelestir(string tur) => tur.ToUpperInvariant() switch
    {
        "POLYLINE" or "POLYLINE2D" => "LWPOLYLINE",
        var t when t.Contains("DIMENSION") => "DIMENSION",
        var t when t.Contains("SURFACE") => "SURFACE",
        "PDFUNDERLAY" or "DWFUNDERLAY" or "WIPEOUT" => "IMAGE",
        var t => t,
    };

    static double SecimKatkisi(string komut, IReadOnlyCollection<string> turler)
    {
        if (komut.Length == 0) return 0;
        var t = turler.Select(Sadelestir).ToHashSet();
        if (t.Contains("MTEXT")) t.Add("TEXT");
        if (YalnizTur.TryGetValue(komut, out var g)) return t.Contains(g) ? 0.35 : -0.35;
        if (t.Count == 1 && t.Contains("3DSOLID") && Duzlemsel.Contains(komut)) return -0.35;
        foreach (var x in t) if (Oneriler.TryGetValue(x, out var o) && o.Contains(komut)) return 0.12;
        return 0;
    }

    /// <summary>Seçili nesnelerle en çok yapılan işler.</summary>
    public static List<string> SecimOnerileri(IReadOnlyCollection<string> turler, int adet = 8)
    {
        var l = new List<string>();
        var t = turler.Select(Sadelestir).Distinct().ToList();
        if (t.Count == 1 && Oneriler.TryGetValue(t[0], out var o)) l.AddRange(o.Take(5));
        l.AddRange(GenelOneri.Where(x => !l.Contains(x)));
        return l.Take(adet).ToList();
    }

    public static bool SecimiSoruyor(string soru) => Kelimeler(soru).Any(SecimSozu.Contains);
}
