using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.Windows;

namespace AutocadAsistan;

/// <summary>
/// İmlecin üzerinde beklediği arayüz öğesini tanır. AutoCAD'in ipucu kutusu açılınca hangi öğeye ait
/// olduğuna bakar, Türkçe açıklamasını bulur ve panele (istenirse ipucu kutusuna da) yazar.
/// </summary>
sealed class OgeIzleyici
{
    readonly BilgiBankasi _b;
    readonly Ayarlar _ayar;
    readonly Action<KisaBilgi> _goster;
    readonly ConditionalWeakTable<RibbonToolTip, object> _asil = new();   // eklemeden önceki içerik
    readonly List<WeakReference<RibbonToolTip>> _degisen = new();
    object? _sonIpucu; DateTime _sonZaman;

    public OgeIzleyici(BilgiBankasi b, Ayarlar ayar, Action<KisaBilgi> goster)
    {
        _b = b; _ayar = ayar; _goster = goster;
        // İki bağımsız yol: AutoCAD'in kendi olayı ve WPF'in genel ipucu olayı (durum çubuğu, paletler)
        ComponentManager.ToolTipOpened += (s, _) => Acildi(s);
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((s, _) => Acildi(s)), true);
    }

    void Acildi(object? s) => Gunluk.Guvenli("ipucu", () =>
    {
        if (s is not ToolTip t) return;
        var simdi = DateTime.UtcNow;
        if (ReferenceEquals(_sonIpucu, t.Content) && (simdi - _sonZaman).TotalMilliseconds < 200) return;
        _sonIpucu = t.Content; _sonZaman = simdi;
        if (!Tani(t)) t.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Gunluk.Guvenli("ipucu", () => { if (!Tani(t)) Kaydet(t); }));
    });

    bool Tani(ToolTip t)
    {
        var (makro, komut, baslik, metin, ribbonIpucu) = Oku(t);
        var k = _b.OgeBul(makro, komut, baslik, metin);
        if (k == null) return false;
        _goster(k);
        if (_ayar.TurkceIpucu && ribbonIpucu != null) IpucunaEkle(ribbonIpucu, k);
        return true;
    }

    static (string? makro, string? komut, string? baslik, string? metin, RibbonToolTip? ipucu) Oku(ToolTip t)
    {
        string? makro = null, komut = null, baslik = null, metin = null; RibbonToolTip? rt = null;
        switch (t.Content)
        {
            case RibbonToolTip r: rt = r; komut = r.Command; baslik = r.Title; metin = r.Content as string; break;
            case string s: metin = s; break;
            case DependencyObject d: metin = MetinTopla(d); break;
        }
        DependencyObject? h = t.PlacementTarget;
        for (int i = 0; h != null && i < 14; i++)
        {
            if (h is FrameworkElement f && OgeOku(f) is { } oge)
            {
                if (oge is RibbonListButton { Current: { } simdiki }) oge = simdiki;
                if (oge is Autodesk.AutoCAD.Ribbon.RibbonCommandButton b) makro = b.MenuMacroId;
                baslik ??= oge.Text ?? oge.Name;
                if (oge.ToolTip is RibbonToolTip r2) { rt ??= r2; komut ??= r2.Command; }
                break;
            }
            h = h is Visual ? VisualTreeHelper.GetParent(h) : LogicalTreeHelper.GetParent(h);
        }
        return (makro, komut, baslik, metin, rt);
    }

    /// <summary>Ekrandaki WPF öğesinin temsil ettiği şerit öğesi.</summary>
    public static RibbonItem? OgeOku(FrameworkElement f) =>
        f.DataContext as RibbonItem ?? (f as ContentControl)?.Content as RibbonItem ?? (f as ContentPresenter)?.Content as RibbonItem;

    static string MetinTopla(DependencyObject d)
    {
        var l = new List<string>();
        void Gez(DependencyObject x, int derinlik)
        {
            if (derinlik > 8 || l.Count > 12) return;
            if (x is TextBlock { Text.Length: > 0 } t) l.Add(t.Text);
            foreach (var c in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) Gez(c, derinlik + 1);
        }
        Gez(d, 0);
        return string.Join(" ", l);
    }

    void IpucunaEkle(RibbonToolTip r, KisaBilgi k)
    {
        if (_asil.TryGetValue(r, out _) || r.Content is not (null or string)) return;
        var asil = r.Content as string ?? "";
        if (asil.Contains(k.Aciklama)) return;
        _asil.Add(r, asil);
        _degisen.Add(new WeakReference<RibbonToolTip>(r));
        r.Content = $"{k.Baslik}: {k.Aciklama}" + (asil.Length > 0 ? "\n\n" + asil : "");
    }

    /// <summary>Türkçe ipucu kapatılınca eklenen yazıları geri alır.</summary>
    public void AyarDegisti() => Gunluk.Guvenli("ipucu ayarı", () =>
    {
        if (_ayar.TurkceIpucu) return;
        foreach (var w in _degisen)
            if (w.TryGetTarget(out var r) && _asil.TryGetValue(r, out var asil)) { r.Content = asil; _asil.Remove(r); }
        _degisen.Clear();
    });

    static void Kaydet(ToolTip t)
    {
        var (makro, komut, baslik, metin, _) = Oku(t);
        if (string.IsNullOrWhiteSpace(makro + komut + baslik + metin)) return;
        Gunluk.Yaz($"Tanınmayan öğe: makro={makro} komut={komut} başlık={baslik} metin={metin} tür={t.Content?.GetType().Name}");
    }
}

/// <summary>Şeritteki düğmenin çevresine birkaç saniyelik mavi çerçeve çizer.</summary>
static class Isaretci
{
    static System.Windows.Window? _pencere;

    public static void Goster(RibbonControl serit, RibbonItem oge)
    {
        var z = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };   // sekme değişimi çizilsin
        z.Tick += (_, _) => { z.Stop(); Gunluk.Guvenli("işaretçi", () => Ciz(serit, oge)); };
        z.Start();
    }

    static void Ciz(RibbonControl serit, RibbonItem oge)
    {
        _pencere?.Close(); _pencere = null;
        if (ElemanBul(serit, oge) is not { } e || PresentationSource.FromVisual(e) is not { } kaynak) return;
        var olcek = kaynak.CompositionTarget.TransformFromDevice;
        var sol = olcek.Transform(e.PointToScreen(new Point(0, 0)));
        var sag = olcek.Transform(e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight)));
        var p = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
            Topmost = true, IsHitTestVisible = false, ResizeMode = ResizeMode.NoResize, Focusable = false,
            Left = sol.X - 4, Top = sol.Y - 4, Width = sag.X - sol.X + 8, Height = sag.Y - sol.Y + 8,
            Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0xB4, 0xFF)), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(5) },
        };
        new WindowInteropHelper(p).Owner = ComponentManager.ApplicationWindow;
        p.Show();
        _pencere = p;
        var kapat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        kapat.Tick += (_, _) => { kapat.Stop(); p.Close(); if (_pencere == p) _pencere = null; };
        kapat.Start();
    }

    static FrameworkElement? ElemanBul(DependencyObject kok, RibbonItem oge)
    {
        int n = VisualTreeHelper.GetChildrenCount(kok);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(kok, i);
            if (c is FrameworkElement f && f.IsVisible && f.ActualWidth > 8 && f.ActualHeight > 8 && ReferenceEquals(OgeIzleyici.OgeOku(f), oge)) return f;
            if (ElemanBul(c, oge) is { } y) return y;
        }
        return null;
    }
}
