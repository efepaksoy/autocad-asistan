using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace AutocadAsistan;

/// <summary>Panelin AutoCAD'den istediği işler. Testte sahte bir karşılığı kullanılır.</summary>
public interface IAutoCad
{
    /// <summary>Komutu başlatır. Başlatamazsa kullanıcıya gösterilecek nedeni, başlattıysa boş metin döndürür.</summary>
    string KomutBaslat(string komut);
    /// <summary>Komutun düğmesini şeritte açıp işaretler; kullanıcıya gösterilecek kısa metni döndürür.</summary>
    string SeritteGoster(string komut);
    object? DegiskenOku(string ad);
    void GunlukKlasoruAc();
    /// <summary>Açık çizimi denetim için okur; çizim yoksa null.</summary>
    CizimVerisi? CizimiOku();
    /// <summary>Verilen yere yaklaşır ve nesneleri seçer. Yapamazsa kullanıcıya gösterilecek nedeni döndürür.</summary>
    string YereGit(Yer yer);
    /// <summary>Çalışan komuta bir seçenek harfi gönderir.</summary>
    void SecenekGonder(string yazi);
    bool KatmanVar(string ad);
}

public sealed class Panel : UserControl
{
    readonly BilgiBankasi _b;
    Motor _motor;
    readonly IAutoCad _cad;
    readonly Ayarlar _ayar;
    readonly YerelZeka? _zeka;                   // Ollama kurulu değilse null
    CancellationTokenSource? _zekaIptal;
    (string soru, ZekaYaniti yanit)? _sonZeka;   // geri dönünce yeniden sormamak için

    readonly StackPanel _icerik;
    readonly ScrollViewer _kaydirma;
    readonly TextBox _soru;
    readonly TextBlock _canliEtiket, _canliBaslik, _canliKisayol, _canliMetin, _secimMetni;
    readonly WrapPanel _secimRozet, _canliSecenek;
    readonly FrameworkElement _secimSeridi;
    readonly RadioButton _sekmeSor, _sekmeKomut, _sekmeArayuz, _sekmeDers, _sekmeStatik;

    readonly Stack<(Action Ekran, RadioButton Sekme, double Kayma)> _gecmis = new();
    readonly HashSet<string> _acikGruplar = new();   // Komutlar sekmesinde açık bırakılan gruplar
    TextBlock? _durumYazi; Func<string>? _durumMetni; string _durumSon = "";   // "şu an açık / kapalı" satırı
    (int ders, int adim) _elleAcilan = (-1, -1);     // kullanıcının işaretini kaldırdığı adım: kendiliğinden işaretleme
    Action _simdiki;
    IReadOnlyDictionary<string, int> _secim = new Dictionary<string, int>();
    Kart? _canliKart;
    readonly List<string> _calisanlar = new();   // iç içe çalışan komutlar (çizgi çizerken yakınlaştırma gibi)
    int _aktifDers = -1;                         // ilerlemesi izlenen ders
    bool _dersEkranda;
    Action? _istemGoster;                        // komut sürerken üst bölümü geri getirmek için
    string _dersUyari = "";                      // son denemede neyin yanlış olduğu
    string _secimYazisi = "";                   // seçili tek yazının içeriği
    readonly DispatcherTimer _canliSifirla;

    public Panel(BilgiBankasi b, Motor motor, IAutoCad cad, Ayarlar ayar, YerelZeka? zeka = null)
    {
        _b = b; _motor = motor; _cad = cad; _ayar = ayar; _zeka = zeka;
        foreach (var (soru, kart) in _ayar.Ogrenilen) _motor.Ogren(soru, kart);
        TemaAyarla(true);

        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml")!;
        var kok = (FrameworkElement)XamlReader.Load(s);
        Content = kok;
        T Bul<T>(string ad) where T : class => (T)kok.FindName(ad);

        _icerik = Bul<StackPanel>("Icerik");
        _kaydirma = Bul<ScrollViewer>("Kaydirma");
        _soru = Bul<TextBox>("SoruKutusu");
        _canliEtiket = Bul<TextBlock>("CanliEtiket");
        _canliBaslik = Bul<TextBlock>("CanliBaslik");
        _canliKisayol = Bul<TextBlock>("CanliKisayol");
        _canliMetin = Bul<TextBlock>("CanliMetin");
        _secimMetni = Bul<TextBlock>("SecimMetni");
        _secimRozet = Bul<WrapPanel>("SecimRozetleri");
        _secimSeridi = Bul<FrameworkElement>("SecimSeridi");
        _sekmeSor = Bul<RadioButton>("SekmeSor");
        _sekmeKomut = Bul<RadioButton>("SekmeKomut");
        _sekmeArayuz = Bul<RadioButton>("SekmeArayuz");
        _sekmeDers = Bul<RadioButton>("SekmeDers");
        _sekmeStatik = Bul<RadioButton>("SekmeStatik");
        _canliSecenek = Bul<WrapPanel>("CanliSecenek");

        Bul<Button>("SorDugme").Click += (_, _) => Gunluk.Guvenli("sor", () => Sor(_soru.Text));
        _soru.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Gunluk.Guvenli("sor", () => Sor(_soru.Text)); } };
        _sekmeSor.Click += (_, _) => SekmeAc(SorEkrani);
        _sekmeKomut.Click += (_, _) => SekmeAc(KomutEkrani);
        _sekmeArayuz.Click += (_, _) => SekmeAc(ArayuzEkrani);
        _sekmeDers.Click += (_, _) => SekmeAc(DersEkrani);
        _sekmeStatik.Click += (_, _) => SekmeAc(StatikEkrani);
        Bul<Button>("CanliDugme").Click += (_, _) => { if (_canliKart != null) KartAc(_canliKart); };

        var kutu = Bul<Popup>("AyarKutusu");
        var unut = Bul<Button>("AyarUnut");
        Bul<Button>("AyarDugme").Click += (_, _) => 
        {
            unut.Content = $"Öğrettiklerimi unut ({_ayar.Ogrenilen.Count})";
            unut.Visibility = _ayar.Ogrenilen.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            TemaKopyala(Bul<FrameworkElement>("AyarIcerik")); kutu.IsOpen = true;
        };
        unut.Click += (_, _) => { kutu.IsOpen = false; _ayar.Degistir(() => _ayar.Ogrenilen.Clear()); _motor = new Motor(_b); };
        kutu.Opened += (_, _) => Gunluk.Guvenli("ayar", () => { _ayar.Tazele(); IpucuAyariDegisti?.Invoke(); });
        void Bagla(string ad, Func<bool> oku, Action<bool> yaz)
        {
            var c = Bul<CheckBox>(ad); c.IsChecked = oku();
            kutu.Opened += (_, _) => c.IsChecked = oku();        // öteki AutoCAD penceresinde değişmiş olabilir
            c.Click += (_, _) => Gunluk.Guvenli("ayar", () => _ayar.Degistir(() => yaz(c.IsChecked == true)));
        }
        Bagla("AyarKisayol", () => _ayar.KisayolOner, v => _ayar.KisayolOner = v);
        Bagla("AyarZeka", () => _ayar.YerelZeka, v => _ayar.YerelZeka = v);
        if (_zeka == null) Bul<CheckBox>("AyarZeka").Visibility = Visibility.Collapsed;
        Bagla("AyarIpucu", () => _ayar.TurkceIpucu, v => { _ayar.TurkceIpucu = v; IpucuAyariDegisti?.Invoke(); });
        Bagla("AyarKomut", () => _ayar.KomutuAnlat, v => _ayar.KomutuAnlat = v);
        Bagla("AyarAcilis", () => _ayar.AcilistaAc, v => _ayar.AcilistaAc = v);
        Bul<Button>("AyarGunluk").Click += (_, _) => { kutu.IsOpen = false; _cad.GunlukKlasoruAc(); };

        _canliSifirla = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _canliSifirla.Tick += (_, _) => { _canliSifirla.Stop(); Gunluk.Guvenli("canlı bölüm", CanliBosalt); };
        CanliBosalt();
        _simdiki = SorEkrani;
        _oncekiSekme = _sekmeSor;
        SorEkrani();
    }

    /// <summary>Kullanıcı Türkçe ipucu ayarını değiştirdiğinde tetiklenir.</summary>
    public event Action? IpucuAyariDegisti;

    public bool DersAcik => _aktifDers >= 0;
    public bool KomutCalisiyor => _calisanlar.Count > 0;

    public bool YaziyaOdakli => _soru.IsKeyboardFocusWithin || IsKeyboardFocusWithin;

    // ---------- Tema ----------

    public void TemaAyarla(bool koyu)
    {
        void R(string ad, string renk) { var f = new SolidColorBrush((Color)ColorConverter.ConvertFromString(renk)); f.Freeze(); Resources[ad] = f; }
        if (koyu)
        {
            R("Zemin", "#3B4453"); R("Yuzey", "#475162"); R("Girinti", "#2B323D"); R("Kenar", "#5F6B7E");
            R("Yazi", "#F3F5F8"); R("Soluk", "#BCC5D2"); R("Vurgu", "#74C7F5"); R("Dugme", "#0B76B0"); R("Uyari", "#FFC96B");
        }
        else
        {
            R("Zemin", "#F5F6F7"); R("Yuzey", "#FFFFFF"); R("Girinti", "#E6EAEE"); R("Kenar", "#C5CCD5");
            R("Yazi", "#1D2530"); R("Soluk", "#55606F"); R("Vurgu", "#0A66A0"); R("Dugme", "#0B70A8"); R("Uyari", "#8A4B00");
        }
    }

    // Açılır pencere ayrı bir ağaçta durur; renkleri elle aktar
    void TemaKopyala(FrameworkElement hedef)
    {
        foreach (var k in new[] { "Zemin", "Yuzey", "Girinti", "Kenar", "Yazi", "Soluk", "Vurgu", "Dugme" }) hedef.Resources[k] = Resources[k];
    }

    // ---------- Canlı açıklama ----------

    void CanliYaz(string etiket, string baslik, string metin, string kisayol, Kart? kart)
    {
        _canliEtiket.Text = etiket; _canliBaslik.Text = baslik; _canliKisayol.Text = kisayol;
        YaziKoy(_canliMetin, metin);
        _canliKart = kart;
        _canliSecenek.Children.Clear();
        _canliSecenek.Visibility = Visibility.Collapsed;
    }

    void CanliBosalt()
    {
        if (_calisanlar.Count > 0 && _ayar.KomutuAnlat) { _istemGoster?.Invoke(); return; }
        _istemGoster = null;
        CanliYaz("Üzerinde beklediğin öğe", "Bir düğmenin üzerinde bekle",
            "Şeritteki ya da alttaki durum çubuğundaki bir düğmenin üzerinde durunca ne işe yaradığı burada yazar.", "", null);
    }

    /// <summary>İmleç bir arayüz öğesinin üzerinde bekledi.</summary>
    public void OgeGoster(KisaBilgi k)
    {
        string kod = k.Kart?.Kod is { Length: > 0 } c && k.Kart!.Tur is Tur.Komut or Tur.KisaKomut ? k.Kart!.Kod : "";
        CanliYaz(kod.Length > 0 ? kod : "Üzerinde beklediğin öğe", k.Baslik, k.Aciklama, k.Kisayol.Length > 0 ? k.Kisayol : k.Kart?.Kisayol ?? "", k.Kart);
        // Komut sürüyorsa kısa süre sonra AutoCAD'in sorusuna dön
        _canliSifirla.Stop(); _canliSifirla.Interval = TimeSpan.FromSeconds(_calisanlar.Count > 0 ? 5 : 20); _canliSifirla.Start();
    }

    // ---------- AutoCAD'den gelen haberler ----------

    public void KomutBasladi(string ad)
    {
        var k = _b.KomutBul(ad);
        if (k == null) return;
        _calisanlar.Add(ad);
        _istemGoster = null;
        if (k.Tur == Tur.Komut) { _istemGoster = () => KomutuAnlat(k); KomutuAnlat(k); }
    }

    void KomutuAnlat(Kart k)
    {
        if (!_ayar.KomutuAnlat) return;
        _canliSifirla.Stop();
        // Komut zaten başladı: "TR yazıp Enter'a bas" bölümünü atla
        var adimlar = k.Adimlar.Select(BaslatmayiAt).Where(x => x.Length > 0).Take(3).Select((x, i) => $"{i + 1}. {x}");
        var metin = string.Join("\n", adimlar);
        CanliYaz($"Çalışan komut: {k.Kod}", k.Ad, metin.Length > 0 ? metin : k.Aciklama, "Esc: iptal", k);
    }

    /// <summary>AutoCAD komut satırında bir şey sordu: Türkçesini ve seçeneklerini göster.</summary>
    /// <returns>Çevrilebildiyse true.</returns>
    public bool IstemGeldi(string mesaj, IReadOnlyList<string>? anahtarlar = null)
    {
        if (!_ayar.KomutuAnlat || _calisanlar.Count == 0) return true;
        var ad = _calisanlar[^1];
        var c = _b.Istemler.Cevir(ad, mesaj, anahtarlar);
        if (c == null) return false;
        _canliSifirla.Stop();
        _istemGoster = () => IstemCiz(ad, c);
        IstemCiz(ad, c);
        return true;
    }

    void IstemCiz(string ad, IstemCevirisi c)
    {
        var k = _b.KomutBul(ad);
        CanliYaz($"Çalışan komut: {k?.Kod ?? ad}", c.Metin, c.Varsayilan.Length > 0 ? $"Boş Enter: {c.Varsayilan}" : "", "Esc: iptal", k);
        foreach (var o in c.Secenekler)
        {
            var d = Dugme("Rozet", null, () => _cad.SecenekGonder(o.Yaz));
            d.Content = Yazi($"{o.Yaz} {o.Turkce}", 12);
            d.Padding = new Thickness(7, 2, 7, 2); d.Margin = new Thickness(0, 0, 5, 5); d.Focusable = false;
            _canliSecenek.Children.Add(d);
        }
        if (_canliSecenek.Children.Count > 0) _canliSecenek.Visibility = Visibility.Visible;
    }

    static string BaslatmayiAt(string a)
    {
        var x = Regex.Replace(a, @"^\S+ yazıp Enter'a bas(\.|,|$)\s*", "", RegexOptions.CultureInvariant);
        return x.Length > 0 ? char.ToUpper(x[0], System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) + x[1..] : "";
    }

    public void KomutBitti(string ad, bool tamam, IReadOnlyList<Sekil>? yeni = null, bool cizdi = false)
    {
        int i = _calisanlar.FindLastIndex(x => string.Equals(x, ad, StringComparison.OrdinalIgnoreCase));
        if (i >= 0)
        {
            _calisanlar.RemoveRange(i, _calisanlar.Count - i);
            if (_calisanlar.Count > 0 && _b.KomutBul(_calisanlar[^1]) is { } ust) { _istemGoster = () => KomutuAnlat(ust); KomutuAnlat(ust); } else CanliBosalt();
        }
        if (tamam || cizdi || yeni is { Count: > 0 })
        {
            // Tutamaç çekmek ya da palet kapatmak komut kullanmak değildir
            var sade = ad.TrimStart('_', '.', '\'').ToUpperInvariant();
            if (!sade.StartsWith("GRIP_", StringComparison.Ordinal) && sade is not ("PROPERTIESCLOSE" or "LAYERCLOSE" or "EXTERNALREFERENCESCLOSE")) _ayar.Kullanim.Say(_b.KomutBul(ad));
            _ayar.KullanimiKaydet();
        }
        if (tamam || yeni is { Count: > 0 }) DersIlerlet(ad, yeni ?? Array.Empty<Sekil>(), !tamam);
    }

    /// <summary>AutoCAD'de çalışan komut kalmadıysa üst bölümü boşaltır.</summary>
    public void KomutlariSifirla()
    {
        if (_calisanlar.Count == 0) return;
        _calisanlar.Clear(); _istemGoster = null; _canliSifirla.Stop(); CanliBosalt();
    }

    public void SecimDegisti(IReadOnlyDictionary<string, int> turler, string yazi = "")
    {
        _secim = turler;
        _secimYazisi = yazi;
        if (turler.Count == 0) { _secimSeridi.Visibility = Visibility.Collapsed; return; }
        _secimMetni.Text = "Seçili: " + string.Join(", ", turler.OrderByDescending(x => x.Value).Take(3).Select(x => $"{x.Value} {TurAdi(x.Key)}"))
            + (turler.Count > 3 ? " ve diğerleri" : "");
        _secimRozet.Children.Clear();
        // Seçilen yazı bir proje kısaltmasıysa ("4Ø16", "S101 30/60") önce onu açıklamayı öner
        if (Donati.Coz(yazi) is { } anlam)
        {
            var d = Dugme("Rozet", $"{(anlam.Ad.Length > 24 ? anlam.Ad[..23] + "…" : anlam.Ad)} ne demek?", () => { _sekmeSor.IsChecked = true; KartAc(anlam); });
            d.SetResourceReference(BackgroundProperty, "Dugme"); d.Foreground = Brushes.White; d.FontWeight = FontWeights.SemiBold;
            _secimRozet.Children.Add(d);
        }
        foreach (var kod in Motor.SecimOnerileri(turler.Keys.ToList(), 7))
        {
            var k = _b.KomutBul(kod);
            if (k == null) continue;
            var d = Dugme("Rozet", KisaAd(k), () => KartAc(k));
            d.ToolTip = k.Baslik;
            _secimRozet.Children.Add(d);
        }
        _secimSeridi.Visibility = Visibility.Visible;
    }

    static string KisaAd(Kart k) { int i = k.Ad.IndexOf('('); return (i > 0 ? k.Ad[..i] : k.Ad).Trim(); }

    static string TurAdi(string dxf) => dxf.ToUpperInvariant() switch
    {
        "LINE" => "çizgi", "LWPOLYLINE" or "POLYLINE" => "polyline", "CIRCLE" => "çember", "ARC" => "yay", "TEXT" or "MTEXT" => "yazı",
        "INSERT" => "blok", "HATCH" => "tarama", "DIMENSION" => "ölçü", "ELLIPSE" => "elips", "SPLINE" => "eğri", "3DSOLID" => "3B katı",
        "MULTILEADER" or "LEADER" => "oklu açıklama", "POINT" => "nokta", "IMAGE" => "resim", "VIEWPORT" => "pafta penceresi", "ACAD_TABLE" => "tablo",
        "REGION" => "bölge", "XLINE" => "sonsuz çizgi", "RAY" => "ışın", "ATTDEF" => "öznitelik", "WIPEOUT" => "maske", "MLINE" => "çift çizgi",
        "PDFUNDERLAY" => "PDF altlığı",
        var t when t.Contains("DIMENSION") => "ölçü", var t when t.Contains("SURFACE") => "yüzey", _ => "nesne",
    };

    // ---------- Ekranlar ----------

    void SekmeAc(Action ekran) { _gecmis.Clear(); Git(ekran, false); }

    void Git(Action ekran, bool gecmiseEkle = true)
    {
        if (gecmiseEkle) _gecmis.Push((_simdiki, _oncekiSekme, _kaydirma.VerticalOffset));
        _zekaIptal?.Cancel(); _durumYazi = null;
        _oncekiSekme = AcikSekme;
        _simdiki = ekran;
        _icerik.Children.Clear();
        _dersEkranda = false;
        if (_gecmis.Count > 0)
        {
            var g = Dugme("Baglanti", "‹ Geri", Geri); g.HorizontalAlignment = HorizontalAlignment.Left; g.Margin = new Thickness(0, 0, 0, 8);
            _icerik.Children.Add(g);
        }
        // Bir ekrandaki hata AutoCAD'e ulaşmasın
        try { ekran(); }
        catch (Exception e) { Gunluk.Yaz("Hata: ekran", e); Ekle(Yazi("Bu ekran açılamadı. Üç nokta > \"Kayıt klasörünü aç\" ile sorun kaydına bakabilirsin.")); }
        _kaydirma.ScrollToTop();
    }

    RadioButton _oncekiSekme = null!;
    RadioButton AcikSekme => _sekmeKomut.IsChecked == true ? _sekmeKomut : _sekmeArayuz.IsChecked == true ? _sekmeArayuz : _sekmeDers.IsChecked == true ? _sekmeDers : _sekmeStatik.IsChecked == true ? _sekmeStatik : _sekmeSor;

    void Geri()
    {
        if (_gecmis.Count == 0) return;
        var (ekran, sekme, kayma) = _gecmis.Pop();
        sekme.IsChecked = true;
        Git(ekran, false);
        _kaydirma.UpdateLayout(); _kaydirma.ScrollToVerticalOffset(kayma);   // kaldığı yere dön
    }

    static readonly string[] Ornekler =
    {
        "Bu çizgiyi kesmek istiyorum", "Seçili nesneyi orantılı büyütmek istiyorum", "Paralel çizgi nasıl çizerim?",
        "1/50 ölçekli çıktı nasıl alınır?", "Düz çizgi çizemiyorum", "S101 30/60 10Ø16 ne demek?",
    };

    void SorEkrani()
    {
        if (_icerik.Children.Count > 0 && _gecmis.Count == 0) _icerik.Children.Clear();
        Ekle(Yazi("Ne yapmak istediğini kendi cümlenle yaz; hangi komutu nasıl kullanacağını göstereyim.", 13, alt: 14));
        KisayolKutusu();
        var denet = Dugme("DugmeTemel", "Çizimimi kontrol et", () => DenetimAc()); denet.HorizontalAlignment = HorizontalAlignment.Left;
        Ekle(denet);
        Ekle(Yazi("Birleşmeyen köşe, eğri çizgi, elle yazılmış ölçü gibi hataları arar. Çizimini değiştirmez.", 12, "Soluk", ust: 4, alt: 16));
        Ekle(Yazi("Örnek sorular", 12, "Soluk", alt: 4));
        foreach (var o in Ornekler)
        {
            var d = Dugme("Satir", null, () => Sor(o)); d.Margin = new Thickness(-8, 0, 0, 0);
            d.Content = Yazi(o, 13, "Vurgu");
            Ekle(d);
        }
        Ekle(Yazi("Yeni başlıyorsan üstteki Dersler sekmesindeki \"İlk adımlar\" ile başla.", 12, "Soluk", ust: 14));
    }

    // Günde bir kez: çok kullandığı komutun kısayolu
    void KisayolKutusu()
    {
        if (!_ayar.KisayolOner || _ayar.Kullanim.BugununKisayolu(_b, DateTime.Now) is not { } k) return;
        var s = new StackPanel();
        s.Children.Add(Yazi("Günün kısayolu", 12, "Vurgu"));
        bool tus = k.Kisayol.Contains('+') || k.Kisayol.Length > 1 && k.Kisayol[0] == 'F' && char.IsDigit(k.Kisayol[1]);
        s.Children.Add(Yazi($"{KisaAd(k)} komutunu {_ayar.Kullanim.Sayac.GetValueOrDefault(k.Kod)} kez kullandın. " + (tus ? $"{k.Kisayol} tuşlarına basman yeter." : $"{k.Kisayol} yazıp Enter'a basman yeter."), 13, alt: 8));
        var w = new WrapPanel(); s.Children.Add(w);
        var kutu = Kutu(s, "Yuzey", 0, 16);
        w.Children.Add(Dugme("Rozet", "Bunu biliyorum", () => { _ayar.Degistir(() => _ayar.Kullanim.Bilinen.Add(k.Kod)); kutu.Visibility = Visibility.Collapsed; }));
        w.Children.Add(Dugme("Rozet", "Komutu anlat", () => KartAc(k)));
        Ekle(kutu);
    }

    public void Sor(string soru)
    {
        soru = soru.Trim();
        if (soru.Length == 0) { _soru.Focus(); return; }
        _soru.Clear();
        _sekmeSor.IsChecked = true;
        var turler = _secim.Keys.ToList();
        bool ilk = true;                                     // geri dönünce aynı soruyu yeniden kaydetme
        Git(() => { bool k = ilk; ilk = false; YanitEkrani(soru, turler, kaydet: k); });
    }

    void YanitEkrani(string soru, List<string> turler, bool duzelt = true, bool kaydet = false)
    {
        var (r, yorum) = _motor.Anla(soru, turler, 4, duzelt);
        bool duzeltildi = yorum.Duzeltmeler.Count > 0;
        Ekle(Yazi(soru, 12, "Soluk", alt: duzeltildi ? 2 : 10));
        if (duzeltildi) Ekle(DuzeltmeSatiri(soru, yorum, turler));

        bool emin = r.Count > 0 && r[0].Puan >= Motor.IyiPuan;
        if (!emin)
        {
            if (kaydet) Ayarlar.AnlasilmayaniYaz(soru);
            if (yorum.Bilinmeyen.Count > 0)
                Ekle(Yazi((yorum.Bilinmeyen.Count == 1 ? "Bu kelimeyi bilmiyorum: " : "Bu kelimeleri bilmiyorum: ") + string.Join(", ", yorum.Bilinmeyen), 15, kalin: true, alt: 4));
            if (r.Count > 0)
            {
                Ekle(Yazi("Tam emin değilim. Şunlardan birini mi arıyorsun?", yorum.Bilinmeyen.Count > 0 ? 13 : 14, kalin: yorum.Bilinmeyen.Count == 0, alt: 6));
                foreach (var x in r) Ekle(KartSatiri(x.Kart, soru: yorum.Metin));
            }
            else
            {
                if (yorum.Bilinmeyen.Count == 0) Ekle(Yazi("Bunun yanıtını bilmiyorum.", 15, kalin: true, alt: 4));
                Ekle(Yazi("Yapmak istediğin işle anlatmayı dene. Örneğin: \"çizgiyi uzatmak\", \"yazıyı büyütmek\", \"pdf almak\"."));
            }
            ZekaKutusu(yorum.Metin, r.Select(x => x.Kart).ToList());
            OgretmeKutusu(yorum.Metin);
            return;
        }
        KartIcerigi(r[0].Kart, turler.Count > 0);
        var diger = r.Skip(1).Where(x => x.Puan >= Math.Max(Motor.AltSinir, r[0].Puan * 0.45)).Take(3).ToList();
        if (diger.Count > 0)
        {
            Ekle(Yazi("Bunu demek istemediysen", 12, "Soluk", ust: 18, alt: 2));
            foreach (var x in diger) Ekle(KartSatiri(x.Kart, soru: yorum.Metin));
        }
        if (r[0].Kart.Grup != "Statik proje") ZekaKutusu(yorum.Metin, r.Select(x => x.Kart).ToList(), "Yanıt işine yaramadı mı?");
    }

    // ---------- Yerel yapay zekâ ----------

    /// <summary>Bilgi bankası yetmeyince bu bilgisayardaki modele sorma düğmesi. Tıklanmadan hiçbir bağlantı kurulmaz.</summary>
    void ZekaKutusu(string soru, List<Kart> kartlar, string baslik = "")
    {
        if (_zeka == null || !_ayar.YerelZeka) return;
        var s = new StackPanel();
        Ekle(Kutu(s, "Girinti", 18, 0));
        if (_sonZeka is { } o && o.soru == soru) { ZekaYaz(s, o.yanit); return; }
        if (baslik.Length > 0) s.Children.Add(Yazi(baslik, 13, kalin: true, alt: 4));
        s.Children.Add(Yazi("Bilgisayarındaki yapay zekâ (Ollama) yanıtlamayı deneyebilir. Soru dışarı gönderilmez. Yanlış yanıt verebilir.", 12, "Soluk", alt: 8));
        var d = Dugme("DugmeTemel", "Yerel yapay zekâya sor", () => ZekayaSor(s, soru, kartlar));
        d.HorizontalAlignment = HorizontalAlignment.Left; d.Padding = new Thickness(10, 4, 10, 4);
        s.Children.Add(d);
    }

    void ZekayaSor(StackPanel s, string soru, List<Kart> kartlar)
    {
        _zekaIptal?.Cancel();
        var iptal = _zekaIptal = new CancellationTokenSource(); var belirtec = iptal.Token;
        s.Children.Clear();
        s.Children.Add(Yazi("Yapay zekâ yanıtlıyor", 12, "Vurgu", alt: 2));
        var metin = Yazi("Bekleniyor. İlk soruda model yüklendiği için bir iki dakika sürebilir.", 13, alt: 8);
        s.Children.Add(metin);
        var dur = Dugme("DugmeTemel", "Durdur", () => { iptal.Cancel(); Hata("Durduruldu."); });
        dur.HorizontalAlignment = HorizontalAlignment.Left; dur.Padding = new Thickness(10, 4, 10, 4);
        s.Children.Add(dur);

        // AutoCAD'in ana iş parçacığı beklemesin: ağ işi arka planda, yazma işi Dispatcher'da
        void Ekranda(Action a) => Dispatcher.BeginInvoke(() => { if (!belirtec.IsCancellationRequested) Gunluk.Guvenli("yapay zekâ", a); });
        void Hata(string m)
        {
            s.Children.Clear();
            s.Children.Add(Yazi(m, 13, alt: 8));
            var y = Dugme("DugmeTemel", "Yeniden dene", () => ZekayaSor(s, soru, kartlar)); y.HorizontalAlignment = HorizontalAlignment.Left; y.Padding = new Thickness(10, 4, 10, 4);
            s.Children.Add(y);
        }
        Task.Run(async () =>
        {
            try
            {
                var modeller = await _zeka!.Modeller(belirtec).ConfigureAwait(false);
                if (modeller.Count == 0) throw new ZekaHatasi("Ollama çalışıyor ama içinde sohbet modeli yok. Ollama penceresinden bir model indirip yeniden dene.");
                var y = await _zeka.Sor(soru, kartlar, modeller[0], t => { if (t.Length > 0) Ekranda(() => YaziKoy(metin, t)); }, belirtec).ConfigureAwait(false);
                Ekranda(() => { _sonZeka = (soru, y); ZekaYaz(s, y); });
            }
            catch (OperationCanceledException) when (belirtec.IsCancellationRequested) { }
            catch (ZekaHatasi e) { Gunluk.Yaz("Yapay zekâ: " + e.Message, e.InnerException); Ekranda(() => Hata(e.Message)); }
            catch (Exception e) { Gunluk.Yaz("Hata: yapay zekâ", e); Ekranda(() => Hata("Yanıt alınamadı.")); }
        });
    }

    void ZekaYaz(StackPanel s, ZekaYaniti y)
    {
        s.Children.Clear();
        s.Children.Add(Yazi("Yapay zekâ yanıtı · doğru olmayabilir", 12, "Uyari", alt: 4));
        s.Children.Add(Yazi(y.Metin, 13, alt: 8));
        if (y.Supheli.Count > 0) s.Children.Add(Yazi("Şu adları bilgi bankamda bulamadım, uydurma olabilir: " + string.Join(", ", y.Supheli), 12, "Uyari", alt: 8));
        if (y.Kartlar.Count == 0) return;
        s.Children.Add(Yazi("Uygulamadan önce komutun kendi kartına bak:", 12, "Soluk", alt: 4));
        var w = new WrapPanel(); s.Children.Add(w);
        foreach (var k in y.Kartlar.Take(8)) w.Children.Add(Dugme("Rozet", $"{k.Kod} · {KisaAd(k)}", () => KartAc(k)));
    }

    // "Şöyle anladım: çizgiyi kesmek istiyorum" (düzeltilen kelimeler kalın)
    UIElement DuzeltmeSatiri(string soru, Yorum y, List<string> turler)
    {
        var s = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var t = Yazi("", 13);
        t.Inlines.Add(new Run("Şöyle anladım: "));
        var kalin = y.Duzeltmeler.SelectMany(d => d.Anlasilan.Split(' ')).ToHashSet();
        var kelimeler = y.Metin.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < kelimeler.Length; i++)
        {
            var run = new Run(kelimeler[i] + (i + 1 < kelimeler.Length ? " " : ""));
            if (kalin.Contains(kelimeler[i].Trim('?', '.', ',', '!'))) run.FontWeight = FontWeights.SemiBold;
            t.Inlines.Add(run);
        }
        s.Children.Add(t);
        var d = Dugme("Baglanti", "Yazdığım gibi ara", () => Git(() => YanitEkrani(soru, turler, false), false));
        d.HorizontalAlignment = HorizontalAlignment.Left; d.FontSize = 12;
        s.Children.Add(d);
        return s;
    }

    // Yanıt bulunamayınca: kullanıcı aradığı komutu seçer, panel o soruyu öğrenir
    void OgretmeKutusu(string soru)
    {
        Ekle(Yazi("Aradığın komutu biliyor musun?", 13, kalin: true, ust: 18));
        Ekle(Yazi("Buradan seçersen bu soruyu ve içindeki kelimeleri öğrenirim.", 12, "Soluk", alt: 6));
        var kutu = new TextBox { Tag = "Komut ara: kırp, trim, tr", Style = (Style)((FrameworkElement)Content).FindResource("Kutu") };
        var liste = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        kutu.TextChanged += (_, _) => Gunluk.Guvenli("komut ara", () =>
        {
            liste.Children.Clear();
            foreach (var k in KomutSuz(kutu.Text, 6)) liste.Children.Add(KartSatiri(k, kisa: true, tik: () => { Ogret(soru, k); KartAc(k); }));
        });
        Ekle(kutu); Ekle(liste);
    }

    void Ogret(string soru, Kart k)
    {
        _ayar.Degistir(() => _ayar.Ogrenilen[soru] = k.Anahtar);
        _motor.Ogren(soru, k.Anahtar);
    }

    // Bir sorunun yanıt listesinden açılan kart: "aradığın buysa hatırlayayım"
    void HatirlaKutusu(string soru, Kart k)
    {
        var s = new StackPanel();
        s.Children.Add(Yazi($"\"{soru}\" yazınca hep bunu mu göstereyim?", 12, alt: 6));
        var kutu = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 10), Margin = new Thickness(0, 14, 0, 0), Child = s };
        kutu.SetResourceReference(Border.BackgroundProperty, "Girinti");
        var d = Dugme("DugmeTemel", "Evet, hatırla", () => { Ogret(soru, k); s.Children.Clear(); s.Children.Add(Yazi("Tamam, bundan sonra ilk bunu göstereceğim.", 12)); });
        d.HorizontalAlignment = HorizontalAlignment.Left; d.Padding = new Thickness(10, 4, 10, 4);
        s.Children.Add(d);
        Ekle(kutu);
    }

    void KartAc(Kart k, string? soru = null) => Git(() =>
    {
        KartIcerigi(k, _secim.Count > 0);
        if (soru != null && _ayar.Ogrenilen.GetValueOrDefault(soru) != k.Anahtar) HatirlaKutusu(soru, k);
        var ilgili = k.Ilgili.Select(_b.KomutBul).Where(x => x != null && x != k).Distinct().ToList();
        if (ilgili.Count > 0)
        {
            Ekle(Yazi("İlgili komutlar", 12, "Soluk", ust: 18, alt: 2));
            foreach (var i in ilgili) Ekle(KartSatiri(i!));
        }
    });

    void KartIcerigi(Kart k, bool secimVar)
    {
        // Başlık: Türkçe ad büyük, komut adı ve kısayol altında
        Ekle(Yazi(k.Ad, 17, kalin: true, alt: 1, satir: 23));
        bool komut = k.Kod.Length > 0;
        if (komut || k.Kisayol.Length > 0 || k.Nerede.Length > 0)
        {
            string Satir()
            {
                var parca = new List<string>();
                if (komut) parca.Add(k.Kod);
                if (k.Kisayol.Length > 0) parca.Add(komut ? $"kısayolu {k.Kisayol}" : k.Kisayol);
                if (k.Nerede.Length > 0) parca.Add(k.Nerede);
                if (k.Degisken.Length > 0 && _cad.DegiskenOku(k.Degisken) is { } v) parca.Add(Convert.ToInt32(v) > 0 ? "şu an açık" : "şu an kapalı");
                return string.Join("  ·  ", parca);
            }
            var bilgi = Yazi(Satir(), 12, "Vurgu", alt: 8);
            Ekle(bilgi);
            if (k.Degisken.Length > 0) { _durumYazi = bilgi; _durumMetni = Satir; _durumSon = Satir(); }   // F8'e basınca Nabiz tazeler
        }
        Ekle(Yazi(k.Aciklama, 13, alt: k.Adimlar.Count > 0 ? 10 : 4));

        for (int i = 0; i < k.Adimlar.Count; i++) Ekle(Adim(k.NumarasizAdim || k.Grup == "Statik proje" ? 0 : i + 1, k.Adimlar[i]));

        foreach (var ip in k.Ipuclari)
        {
            var kutu = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 8, 0, 0), Child = Yazi(ip, 12) };
            kutu.SetResourceReference(Border.BackgroundProperty, "Yuzey");
            Ekle(kutu);
        }

        if (!komut) { IlgiliRozetler(k); return; }

        bool baslatilir = k.Kod[0] is not ('-' or '+');
        var dugmeler = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        var bildirim = Yazi("", 12, "Soluk", ust: 8);
        bildirim.Visibility = Visibility.Collapsed;
        if (baslatilir)
        {
            var bas = Dugme("Ana", secimVar && k.SecimiKullanir ? "Seçili nesneyle başlat" : "Komutu başlat", () => { var m = _cad.KomutBaslat(k.Kod); if (m.Length > 0) { YaziKoy(bildirim, m); bildirim.Visibility = Visibility.Visible; } });
            bas.Margin = new Thickness(0, 0, 8, 6);
            dugmeler.Children.Add(bas);
        }
        var yer = _b.SeritYeri(k.Kod);
        if (yer.Length > 0)
        {
            var g = Dugme("DugmeTemel", "Şeritte göster", () => { YaziKoy(bildirim, _cad.SeritteGoster(k.Kod)); bildirim.Visibility = Visibility.Visible; });
            g.Margin = new Thickness(0, 0, 0, 6);
            dugmeler.Children.Add(g);
        }
        Ekle(dugmeler);
        if (secimVar && baslatilir && !k.SecimiKullanir && k.Tur == Tur.Komut)
            Ekle(Yazi("Bu komut nesneyi kendisi sorar; başlatınca yeniden seçmen gerekir.", 12, "Soluk", ust: 2));
        if (yer.Length > 0) Ekle(Yazi($"Şeritteki yeri: {yer}", 12, "Soluk", ust: 2));
        Ekle(bildirim);
    }

    void IlgiliRozetler(Kart k)
    {
        if (k.Ilgili.Count == 0) return;
        var w = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        foreach (var i in k.Ilgili.Select(_b.KomutBul).Where(x => x != null).Distinct())
            w.Children.Add(Dugme("Rozet", $"{i!.Kod} · {KisaAd(i)}", () => KartAc(i)));
        Ekle(w);
    }

    UIElement KartSatiri(Kart k, bool kisa = false, string? soru = null, Action? tik = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sol = new StackPanel();
        sol.Children.Add(Yazi(k.Ad, 13, kalin: true));
        var alt = kisa ? "" : k.NeZaman.Length > 0 ? k.NeZaman : k.Aciklama;
        if (alt.Length > 0) sol.Children.Add(Yazi(alt, 12, "Soluk"));
        g.Children.Add(sol);
        var sag = Yazi(k.Kod.Length > 0 ? k.Kod : k.Kisayol, 12, "Soluk"); sag.Margin = new Thickness(10, 1, 0, 0); sag.TextWrapping = TextWrapping.NoWrap;
        Grid.SetColumn(sag, 1); g.Children.Add(sag);
        var d = Dugme("Satir", null, tik ?? (() => KartAc(k, soru))); d.Content = g; d.Margin = new Thickness(-8, 0, 0, 0);
        return d;
    }

    // ---------- Komutlar ----------

    static readonly string[] GrupSirasi =
    {
        "Çizim", "Değiştirme", "Yazı ve ölçü", "Katman", "Özellikler", "Blok ve referans", "Ölçme", "Seçim", "Görünüm", "Çıktı", "Dosya", "Çizim yardımcıları",
        "Pano", "3B", "Dinamik blok", "Parametrik", "Görselleştirme", "3B yüzey", "3B ağ", "Nokta bulutu", "Express Tools", "Ortak çalışma",
    };

    bool _hepsi;
    string _suzgec = "";

    void KomutEkrani()
    {
        var kutu = new TextBox { Tag = "Komut ara: kırp, trim, tr", Text = _suzgec, Margin = new Thickness(0, 0, 0, 8) };
        kutu.Style = (Style)((FrameworkElement)Content).FindResource("Kutu");
        Ekle(kutu);
        var liste = new StackPanel();
        Ekle(liste);
        void Doldur()
        {
            liste.Children.Clear();
            if (_suzgec.Trim().Length > 0)
            {
                var bulunan = KomutSuz(_suzgec, 30);
                foreach (var k in bulunan) liste.Children.Add(KartSatiri(k));
                if (bulunan.Count == 0) liste.Children.Add(Yazi("Bu adla bir komut yok. Yapmak istediğin işi alttaki kutuya yazıp sorabilirsin.", 13, "Soluk", ust: 6));
                return;
            }
            var sik = _ayar.Kullanim.EnSik(_b, 6);
            if (sik.Count > 0)
            {
                liste.Children.Add(Yazi("Sık kullandıkların", 12, "Soluk", alt: 4));
                var w = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) }; liste.Children.Add(w);
                foreach (var k in sik) w.Children.Add(Dugme("Rozet", $"{k.Kod} · {KisaAd(k)}", () => KartAc(k)));
            }
            var kartlar = _b.Kartlar.Where(k => k.Kod.Length > 0 && (_hepsi || k.Tur == Tur.Komut)).ToLookup(k => k.Grup);
            foreach (var grup in GrupSirasi.Where(g => kartlar.Contains(g)))
            {
                var ex = new Expander { Header = $"{grup} ({kartlar[grup].Count()})" };
                ex.Expanded += (_, _) => Gunluk.Guvenli("komut grubu", () =>
                {
                    _acikGruplar.Add(grup);
                    if (ex.Content != null) return;
                    var s = new StackPanel();
                    foreach (var k in kartlar[grup]) s.Children.Add(KartSatiri(k));
                    ex.Content = s;
                });
                ex.Collapsed += (_, _) => _acikGruplar.Remove(grup);
                ex.IsExpanded = _acikGruplar.Contains(grup);
                liste.Children.Add(ex);
            }
            var t = Dugme("Baglanti", _hepsi ? "Yalnızca sık kullanılanları göster" : "Az kullanılanları da göster", () => { _hepsi = !_hepsi; Doldur(); });
            t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 12, 0, 0);
            liste.Children.Add(t);
        }
        kutu.TextChanged += (_, _) => Gunluk.Guvenli("komut ara", () => { _suzgec = kutu.Text; Doldur(); });
        Doldur();
    }

    /// <summary>Komut listesini süzer; harfi harfine bulamazsa yazım hatasını düzelterek arar.</summary>
    List<Kart> KomutSuz(string metin, int adet)
    {
        var ara = Motor.Sade(metin.Trim());
        if (ara.Length == 0) return new();
        var l = _b.Kartlar.Where(k => k.Kod.Length > 0).Select(k => (k, p: Eslesme(k, ara))).Where(x => x.p > 0)
            .OrderByDescending(x => x.p).ThenBy(x => x.k.Tur).Take(adet).Select(x => x.k).ToList();
        if (l.Count == 0 && ara.Length >= 3) l = _motor.Ara(metin, null, Math.Min(adet, 8)).Where(x => x.Kart.Kod.Length > 0).Select(x => x.Kart).ToList();
        return l;
    }

    static int Eslesme(Kart k, string ara)
    {
        var kod = k.Kod.ToLowerInvariant(); var ad = Motor.Sade(k.Ad);
        if (Motor.Sade(k.Kisayol) == ara) return 100;
        if (kod == ara) return 90;
        if (kod.StartsWith(ara)) return 70;
        if (ad.StartsWith(ara)) return 60;
        if (ad.Split(' ', '(').Any(x => x.StartsWith(ara))) return 50;
        if (k.Anahtarlar.Any(x => Motor.Sade(x).StartsWith(ara))) return 40;
        if (ara.Length >= 3 && (kod.Contains(ara) || ad.Contains(ara))) return 20;
        return 0;
    }

    // ---------- Arayüz ----------

    void ArayuzEkrani()
    {
        Ekle(Yazi("Ekranda ne nerede, ne işe yarar? Bir satıra tıklayınca ayrıntısı açılır.", 13, alt: 6));
        foreach (var g in _b.Kartlar.Where(k => k.Tur == Tur.Arayuz).GroupBy(k => k.Grup))
        {
            Ekle(Yazi(g.Key, 14, kalin: true, ust: 10, alt: 2));
            foreach (var k in g) Ekle(KartSatiri(k, kisa: true));
        }
        Ekle(Yazi("Sık yaşanan sorunlar ve konular", 14, kalin: true, ust: 16, alt: 2));
        foreach (var k in _b.Kartlar.Where(k => k.Tur == Tur.Konu && k.Grup != "Statik proje")) Ekle(KartSatiri(k, kisa: true));
    }

    // ---------- Çizim denetimi ----------

    // Çizim bir kez okunur; karttan geri dönünce sonuç ve "Göster (5 / 12)" sırası yerinde durur
    void DenetimAc(bool ekle = true)
    {
        var c = _cad.CizimiOku();
        var (bulgular, temiz) = c is { Nesneler.Count: > 0 } ? Denetim.Yap(c) : (new List<Bulgu>(), new List<string>());
        var sira = new int[bulgular.Count];
        Git(() => DenetimEkrani(c, bulgular, temiz, sira), ekle);
    }

    void DenetimEkrani(CizimVerisi? c, List<Bulgu> bulgular, List<string> temiz, int[] sira)
    {
        Ekle(Yazi("Çizim denetimi", 17, kalin: true, alt: 4, satir: 23));
        if (c == null || c.Nesneler.Count == 0)
        {
            Ekle(Yazi(c == null ? "Çizim okunamadı. Bir çizim açıp yeniden dene." : "Çizimde henüz bir nesne yok. Bir şeyler çizince buradan kontrol edebilirsin."));
            return;
        }
        int hata = bulgular.Count(x => x.Hata), oneri = bulgular.Count - hata;
        Ekle(Yazi(bulgular.Count == 0 ? "Sorun bulamadım, çizimin temiz görünüyor."
            : (hata > 0 ? $"{hata} hata" : "") + (hata > 0 && oneri > 0 ? ", " : "") + (oneri > 0 ? $"{oneri} öneri" : "") + $" var. {c.Nesneler.Count} nesneye baktım.", 13, alt: 10));
        if (c.Kesildi) Ekle(Yazi("Çizim çok büyük olduğu için yalnızca ilk bölümüne bakabildim.", 12, "Uyari", alt: 10));
        for (int no = 0; no < bulgular.Count; no++)
        {
            var b = bulgular[no]; int n = no;
            var s = new StackPanel();
            s.Children.Add(Yazi(b.Hata ? "Hata" : "Öneri", 12, b.Hata ? "Uyari" : "Vurgu"));
            s.Children.Add(Yazi(b.Baslik, 14, kalin: true, alt: 4));
            s.Children.Add(Yazi(b.Neden, 12, "Soluk", alt: 6));
            s.Children.Add(Yazi(b.Cozum, 13));
            var w = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (b.Yerler.Count > 0)
            {
                Button g = null!; var neden = Yazi("", 12, "Uyari", alt: 4); neden.Visibility = Visibility.Collapsed; s.Children.Add(neden);
                string Ad() => b.Yerler.Count == 1 ? "Göster" : $"Göster ({sira[n] + 1} / {b.Yerler.Count})";
                g = Dugme("DugmeTemel", Ad(), () => { var m = _cad.YereGit(b.Yerler[sira[n]]); YaziKoy(neden, m); neden.Visibility = m.Length > 0 ? Visibility.Visible : Visibility.Collapsed; if (m.Length > 0) return; sira[n] = (sira[n] + 1) % b.Yerler.Count; g.Content = Ad(); });
                g.Padding = new Thickness(10, 4, 10, 4); g.Margin = new Thickness(0, 0, 8, 0);
                w.Children.Add(g);
            }
            if (_b.KomutBul(b.Komut) is { } k)
            {
                var a = Dugme("DugmeTemel", $"{k.Kod} nasıl kullanılır?", () => KartAc(k)); a.Padding = new Thickness(10, 4, 10, 4);
                w.Children.Add(a);
            }
            if (w.Children.Count > 0) s.Children.Add(w);
            var kutu = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 10, 12, 12), Margin = new Thickness(0, 0, 0, 8), Child = s };
            kutu.SetResourceReference(Border.BackgroundProperty, "Yuzey");
            Ekle(kutu);
        }
        if (temiz.Count > 0)
        {
            Ekle(Yazi("Sorunsuz olanlar", 12, "Soluk", ust: 8, alt: 2));
            foreach (var t in temiz) Ekle(Yazi("✓ " + t, 12, "Soluk"));
        }
        var y = Dugme("DugmeTemel", "Yeniden kontrol et", () => DenetimAc(false)); y.HorizontalAlignment = HorizontalAlignment.Left; y.Margin = new Thickness(0, 14, 0, 0);
        Ekle(y);
    }

    // ---------- Statik proje ----------

    void StatikEkrani()
    {
        Ekle(Yazi("Statik projeyi okumayı ve çizmeyi öğren. Bir projede anlamadığın yazıyı seç ya da alttaki kutuya aynen yaz.", 13, alt: 10));
        var w = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var o in new[] { "8Ø16", "Ø8/20/10", "S101 30/60", "K101 25/50", "C30/37", "+3.00" }) w.Children.Add(Dugme("Rozet", o, () => { Git(() => YanitEkrani(o, new())); }));
        Ekle(w);
        Ekle(Yazi("Okumayı öğren", 14, kalin: true, ust: 6, alt: 2));
        foreach (var k in _b.Kartlar.Where(k => k.Grup == "Statik proje")) Ekle(KartSatiri(k, kisa: true));
        Ekle(Yazi("Çizmeyi öğren", 14, kalin: true, ust: 16, alt: 4));
        DersListesi(d => d.Ad.StartsWith("Statik", StringComparison.Ordinal) || d.Ad.StartsWith("Kiriş", StringComparison.Ordinal) || d.Ad.StartsWith("Merdiven", StringComparison.Ordinal));
    }

    // ---------- Dersler ----------

    void DersEkrani()
    {
        _aktifDers = -1;
        Ekle(Yazi("Sırayla yap. Adımı bitirince ölçüsüne bakar, doğruysa kutusunu işaretlerim.", 13, alt: 8));
        DersListesi(_ => true);
    }

    void DersListesi(Func<Ders, bool> hangi)
    {
        for (int i = 0; i < _b.Dersler.Count; i++)
        {
            var d = _b.Dersler[i]; int no = i;
            if (!hangi(d)) continue;
            int biten = _ayar.Biten(d.Ad).Count;
            var s = new StackPanel();
            s.Children.Add(Yazi(d.Ad, 14, kalin: true));
            s.Children.Add(Yazi(d.Aciklama, 12, "Soluk"));
            s.Children.Add(Yazi(biten == 0 ? d.Sure : biten >= d.Adimlar.Count ? "Tamamlandı" : $"{biten} / {d.Adimlar.Count} adım bitti", 12, "Vurgu", ust: 2));
            var b = Dugme("Satir", null, () => Git(() => DersAc(no))); b.Content = s; b.Margin = new Thickness(-8, 0, 0, 4);
            Ekle(b);
        }
    }

    void DersAc(int no)
    {
        if (_aktifDers != no) { _dersUyari = ""; _elleAcilan = (-1, -1); }
        _aktifDers = no;
        _dersEkranda = true;
        var d = _b.Dersler[no];
        var biten = _ayar.Biten(d.Ad);
        int sira = SiradakiAdim(d, biten);
        Ekle(Yazi(d.Ad, 17, kalin: true, alt: 2, satir: 23));
        Ekle(Yazi($"{biten.Count} / {d.Adimlar.Count} adım bitti", 12, "Vurgu", alt: 10));
        FrameworkElement? aktif = null;
        for (int i = 0; i < d.Adimlar.Count; i++)
        {
            int n = i; var a = d.Adimlar[i];
            var s = new StackPanel();
            var metin = Yazi("", 13); YaziKoy(metin, a.Metin);
            var c = new CheckBox { IsChecked = biten.Contains(i), Content = metin };
            c.Click += (_, _) => Gunluk.Guvenli("ders adımı", () => { _dersUyari = ""; _elleAcilan = c.IsChecked == true ? (-1, -1) : (no, n); _ayar.AdimIsaretle(d.Ad, n, c.IsChecked == true); Yenile(); });
            s.Children.Add(c);
            if (i == sira)
            {
                if (_dersUyari.Length > 0)
                {
                    var u = Yazi(_dersUyari, 13, "Uyari", ust: 8); u.Margin = new Thickness(24, 8, 0, 0);
                    s.Children.Add(u);
                    s.Children.Add(new Border { Margin = new Thickness(24, 2, 0, 0), Child = Yazi("Böyle bırakmak istersen adımın kutusunu kendin işaretle.", 12, "Soluk") });
                }
                var alt = new WrapPanel { Margin = new Thickness(24, 8, 0, 0) };
                if (_b.KomutBul(a.Goster) is { } k)
                {
                    var bildirim = Yazi("", 12, "Soluk", ust: 2); bildirim.Margin = new Thickness(24, 2, 0, 0); bildirim.Visibility = Visibility.Collapsed;
                    alt.Children.Add(Dugme("Rozet", $"{k.Kod} nasıl kullanılır?", () => KartAc(k)));
                    if (_b.SeritYeri(k.Kod).Length > 0)
                        alt.Children.Add(Dugme("Rozet", "Şeritte göster", () => { YaziKoy(bildirim, _cad.SeritteGoster(k.Kod)); bildirim.Visibility = Visibility.Visible; }));
                    s.Children.Add(alt); s.Children.Add(bildirim);
                }
            }
            else if (biten.Contains(i)) metin.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
            var kutu = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, i == sira ? 6 : 8), Margin = new Thickness(0, 0, 0, 4), Child = s };
            if (i == sira) { kutu.SetResourceReference(Border.BackgroundProperty, "Yuzey"); aktif = kutu; }
            Ekle(kutu);
        }
        if (sira < 0)
        {
            Ekle(Yazi("Dersi bitirdin.", 14, kalin: true, ust: 10));
            if (no + 1 < _b.Dersler.Count)
            {
                var son = Dugme("Ana", $"Sıradaki ders: {_b.Dersler[no + 1].Ad}", () => Git(() => DersAc(no + 1), false));
                son.HorizontalAlignment = HorizontalAlignment.Left; son.Margin = new Thickness(0, 8, 0, 0);
                Ekle(son);
            }
        }
        if (biten.Count > 0)
        {
            var sifir = Dugme("Baglanti", "Bu dersi baştan başlat", () => { _elleAcilan = (-1, -1); _dersUyari = ""; _ayar.DersiSifirla(d.Ad); Yenile(); });
            sifir.HorizontalAlignment = HorizontalAlignment.Left; sifir.Margin = new Thickness(0, 14, 0, 0);
            Ekle(sifir);
        }
        if (aktif != null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => aktif.BringIntoView());

        void Yenile() => Git(() => DersAc(no), false);
    }

    static int SiradakiAdim(Ders d, HashSet<int> biten)
    {
        for (int i = 0; i < d.Adimlar.Count; i++) if (!biten.Contains(i)) return i;
        return -1;
    }

    void DersIlerlet(string komut, IReadOnlyList<Sekil> yeni, bool iptal = false)
    {
        if (_aktifDers < 0) return;
        var d = _b.Dersler[_aktifDers];
        int sira = SiradakiAdim(d, _ayar.Biten(d.Ad));
        if (sira < 0) return;
        var ad = komut.TrimStart('_', '.', '\'').ToUpperInvariant();
        var a = d.Adimlar[sira];
        if (!a.Komutlar.Contains(ad) || iptal && a.Kontrol.Length == 0) return;   // ölçüsüne bakılamayan adım Esc ile bitmiş sayılmaz
        AdimiBitir(d, sira, DersKontrol.Bak(a.Kontrol, yeni, _cad.KatmanVar) ?? "");
    }

    void AdimiBitir(Ders d, int sira, string uyari)
    {
        int no = _aktifDers;
        if (uyari.Length == 0) _ayar.AdimIsaretle(d.Ad, sira, true);
        else if (uyari == _dersUyari) return;
        _dersUyari = uyari;
        if (_dersEkranda) Git(() => DersAc(no), false);   // başka bir kart okunuyorsa ekranı değiştirme
    }

    /// <summary>AutoCAD boştayken arada bir çağrılır. Katman açma adımının bitip bitmediğine bakar; katman penceresi açık kaldığı için bunun "komut bitti" anı yoktur.</summary>
    public void Nabiz()
    {
        if (_durumYazi != null && _durumMetni!() is var m && m != _durumSon) { _durumSon = m; YaziKoy(_durumYazi, m); }
        if (_aktifDers < 0) return;
        var d = _b.Dersler[_aktifDers];
        int sira = SiradakiAdim(d, _ayar.Biten(d.Ad));
        if (sira < 0 || !d.Adimlar[sira].Kontrol.StartsWith("katmanvar", StringComparison.Ordinal)) return;
        var kontrol = d.Adimlar[sira].Kontrol;
        var uyari = DersKontrol.Bak(kontrol, Array.Empty<Sekil>(), _cad.KatmanVar);
        if (_elleAcilan == (_aktifDers, sira))
        {
            if (uyari == null) return;                       // katmanlar duruyor: işaretini kendisi kaldırdı, geri koyma
            _elleAcilan = (-1, -1);                          // katmanlar eksildi ya da yeni çizime geçti: izlemeye dön
        }
        // Daha hiçbir katmanı açmadıysa hata yapmış değildir; uyarma
        if (uyari != null && !kontrol.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Any(_cad.KatmanVar)) return;
        AdimiBitir(d, sira, uyari ?? "");
    }

    // ---------- Yapı taşları ----------

    void Ekle(UIElement e) => _icerik.Children.Add(e);

    static Border Kutu(UIElement ic, string renk, double ust, double alt)
    {
        var k = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, ust, 0, alt), Child = ic };
        k.SetResourceReference(Border.BackgroundProperty, renk);
        return k;
    }

    TextBlock Yazi(string metin, double boy = 13, string renk = "Yazi", bool kalin = false, double ust = 0, double alt = 0, double satir = 0)
    {
        var t = new TextBlock { FontSize = boy, TextWrapping = TextWrapping.Wrap, LineHeight = satir > 0 ? satir : boy + 5, Margin = new Thickness(0, ust, 0, alt) };
        if (kalin) t.FontWeight = FontWeights.SemiBold;
        t.SetResourceReference(TextBlock.ForegroundProperty, renk);
        YaziKoy(t, metin);
        return t;
    }

    // Klavyeden yazılacak şeyler (TR, Enter, F8, Ctrl+Z, 25,50) kalın görünsün
    static readonly Regex Tus = new(@"(?<![\p{L}\d+'])(Ctrl(\+(Shift|Alt|[A-Z0-9]|Tab))+|Alt\+\d+|[@#]\d[\d.,]*(<\d+)?|\d*%%[cdp]\d*|\d+(\.\d+)?xp|(?=[A-Z\-+]*[A-Z])[A-Z\-+][A-Z0-9\-+]*|3DORBIT|Enter|Esc|Delete|Shift|Tab|F\d{1,2})(?![\p{L}\d])", RegexOptions.CultureInvariant);

    static void YaziKoy(TextBlock t, string metin)
    {
        t.Inlines.Clear();
        int son = 0;
        foreach (Match m in Tus.Matches(metin))
        {
            if (m.Value is "I" && m.Length == metin.Length) continue;
            if (m.Index > son) t.Inlines.Add(new Run(metin[son..m.Index]));
            t.Inlines.Add(new Run(m.Value) { FontWeight = FontWeights.SemiBold });
            son = m.Index + m.Length;
        }
        if (son < metin.Length) t.Inlines.Add(new Run(metin[son..]));
    }

    UIElement Adim(int no, string metin)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(no > 0 ? 22 : 14) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(Yazi(no > 0 ? $"{no}." : "•", 13, "Vurgu"));
        var m = Yazi(metin); Grid.SetColumn(m, 1); g.Children.Add(m);
        return g;
    }

    Button Dugme(string bicim, string? yazi, Action tik)
    {
        var b = new Button { Content = yazi, Style = (Style)((FrameworkElement)Content).FindResource(bicim) };
        b.Click += (_, _) => Gunluk.Guvenli("panel düğmesi", tik);   // hata AutoCAD'e ulaşmasın
        return b;
    }
}
