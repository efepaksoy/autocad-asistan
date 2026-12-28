using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using Autodesk.Windows;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(AutocadAsistan.Eklenti))]
[assembly: CommandClass(typeof(AutocadAsistan.Eklenti))]

namespace AutocadAsistan;

/// <summary>AutoCAD'in yüklediği giriş noktası. AutoCAD ile panel arasındaki bağı kurar.</summary>
public sealed class Eklenti : IExtensionApplication
{
    static readonly Guid PaletKimligi = new("7B0E6E0B-6C1F-4B7E-9B52-0F6B1B7C2A27");
    const string SekmeKimligi = "ClaudeAutocadAsistanSekmesi";

    static Eklenti? _ben;
    BilgiBankasi _bilgi = null!;
    Motor _motor = null!;
    Ayarlar _ayar = null!;
    PaletteSet? _palet;
    Panel? _panel;
    OgeIzleyici? _oge;
    bool _secimDegisti, _ilkAcilisBekliyor;
    DateTime _seritKontrol;
    readonly HashSet<Document> _bagli = new();
    readonly List<Autodesk.AutoCAD.DatabaseServices.ObjectId> _yeni = new();   // çalışan komutun eklediği nesneler
    readonly List<string> _ic = new();           // iç içe çalışan komutlar: LINE sürerken 'ZOOM gibi
    DateTime _nabiz, _komutBasi; bool _istemGeldi; string _sonIstem = "";

    public void Initialize()
    {
        _ben = this;
        Gunluk.Guvenli("başlatma", () =>
        {
            _ayar = Ayarlar.Yukle();
            _bilgi = BilgiBankasi.Yukle();
            _motor = new Motor(_bilgi);
            _ilkAcilisBekliyor = _ayar.AcilistaAc;

            var dm = AcApp.DocumentManager;
            foreach (Document d in dm) Bagla(d);
            dm.DocumentCreated += (_, e) => Gunluk.Guvenli("çizim açıldı", () => Bagla(e.Document));
            dm.DocumentActivated += (_, _) => _secimDegisti = true;
            dm.DocumentToBeDestroyed += (_, e) => Gunluk.Guvenli("çizim kapandı", () => { Ayir(e.Document); _secimDegisti = true; });
            AcApp.Idle += Bosta;
            AcApp.SystemVariableChanged += (_, e) => Gunluk.Guvenli("ayar değişti", () =>
            {
                if (e.Name.Equals("COLORTHEME", StringComparison.OrdinalIgnoreCase)) _panel?.TemaAyarla(KoyuTema());
            });
            _oge = new OgeIzleyici(_bilgi, _ayar, k => { if (_palet is { Visible: true }) _panel?.OgeGoster(k); });
        });
    }

    public void Terminate() => Gunluk.Guvenli("kapanış", () => { if (_panel != null) _ayar.KullanimiKaydet(hemen: true); });   // panel hiç açılmadıysa dosya oluşmasın: ilk yerleşim dosyanın yokluğuna bakar

    /// <summary>Paneli açar; açıksa kapatır.</summary>
    [CommandMethod("ASISTAN", CommandFlags.Modal | CommandFlags.NoHistory)]
    public static void AsistanKomutu() => Gunluk.Guvenli("ASISTAN komutu", () => _ben?.AcKapat());

    void AcKapat() { if (_palet is { Visible: true } p) p.Visible = false; else PaneliAc(); }

    static bool KoyuTema() { try { return Convert.ToInt32(AcApp.GetSystemVariable("COLORTHEME")) == 0; } catch { return true; } }

    void PaneliAc()
    {
        if (_palet == null)
        {
            _panel = new Panel(_bilgi, _motor, new CadBaglantisi(_bilgi), _ayar, YerelZeka.Kurulu() ? new YerelZeka(_bilgi) : null);
            _panel.TemaAyarla(KoyuTema());
            _panel.IpucuAyariDegisti += () => _oge?.AyarDegisti();
            _panel.IsKeyboardFocusWithinChanged += (_, e) => { if (_palet != null) _palet.KeepFocus = (bool)e.NewValue; };
            _panel.Loaded += (_, _) => Gunluk.Guvenli("klavye", () => KlavyeyiBagla(_panel));
            _palet = new PaletteSet("AutoCAD Asistan", PaletKimligi)
            {
                Style = PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowCloseButton | PaletteSetStyles.ShowPropertiesMenu,
                DockEnabled = DockSides.Left | DockSides.Right,
                MinimumSize = new System.Drawing.Size(320, 420),
            };
            _palet.AddVisual("Asistan", _panel, true);
            _palet.Visible = true;                       // yerleşim ancak görünürken ayarlanabilir
            bool ilkKez = !File.Exists(Path.Combine(Ayarlar.Klasor, "ayarlar.json"));
            if (ilkKez) { _palet.Size = new System.Drawing.Size(350, 760); _palet.Dock = DockSides.Right; _ayar.Kaydet(); }
        }
        _palet.Visible = true;
        _secimDegisti = true;
    }

    // Win32 içinde duran WPF kutusuna bütün tuşların (Enter, oklar, Türkçe harfler) ulaşması için
    static void KlavyeyiBagla(Visual v)
    {
        if (PresentationSource.FromVisual(v) is not HwndSource s) return;
        s.RemoveHook(TusKancasi); s.AddHook(TusKancasi);
    }

    static IntPtr TusKancasi(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool islendi)
    {
        if (msg != 0x0087) return IntPtr.Zero;           // WM_GETDLGCODE
        islendi = true;
        return new IntPtr(0x0001 | 0x0004 | 0x0080 | 0x0008);   // oklar, tüm tuşlar, karakterler, seçim
    }

    // ---------- Çizim olayları ----------

    void Bagla(Document? d)
    {
        if (d == null || !_bagli.Add(d)) return;
        d.CommandWillStart += KomutBasladi;
        d.CommandEnded += KomutBitti;
        d.CommandCancelled += KomutIptal;
        d.CommandFailed += KomutIptal;
        d.ImpliedSelectionChanged += SecimDegisti;
        d.Database.ObjectAppended += NesneEklendi;
        IstemleriBagla(d.Editor);
    }

    void Ayir(Document? d)
    {
        if (d == null || !_bagli.Remove(d)) return;
        d.CommandWillStart -= KomutBasladi;
        d.CommandEnded -= KomutBitti;
        d.CommandCancelled -= KomutIptal;
        d.CommandFailed -= KomutIptal;
        d.ImpliedSelectionChanged -= SecimDegisti;
        d.Database.ObjectAppended -= NesneEklendi;
    }

    void SecimDegisti(object? s, EventArgs e) => _secimDegisti = true;
    void KomutBasladi(object? s, CommandEventArgs e)
    {
        if (_ic.Count == 0) _yeni.Clear();                   // iç içe komut, dıştakinin çizdiklerini unutturmasın
        _ic.Add(e.GlobalCommandName);
        IstemiSifirla();
        Panelde("komut başladı", () => _panel!.KomutBasladi(e.GlobalCommandName));
    }

    void IstemiSifirla() { _komutBasi = DateTime.UtcNow; _istemGeldi = false; _sonIstem = ""; }

    void KomutBitti(object? s, CommandEventArgs e) => KomutSonu(s, e.GlobalCommandName, true);

    // Esc ile bırakılan LINE, COPY, OFFSET, DONUT o ana kadar çizdiklerini korur; ders bunları da saymalı
    void KomutIptal(object? s, CommandEventArgs e) => KomutSonu(s, e.GlobalCommandName, false);

    void KomutSonu(object? s, string ad, bool tamam)
    {
        int i = _ic.FindLastIndex(x => x == ad);
        if (i >= 0) _ic.RemoveRange(i, _ic.Count - i);
        if (_ic.Count > 0)
        {
            IstemiSifirla();                                 // dıştaki komut sorusunu yeniden sorabilir
            Panelde("iç komut bitti", () => _panel!.KomutBitti(ad, tamam));
            return;
        }
        Panelde("komut bitti", () =>
        {
            List<Sekil>? sekiller = null;
            if (_yeni.Count > 0 && _panel!.DersAcik && s is Document d)
                Gunluk.Guvenli("ders ölçüsü", () => sekiller = CizimOkuyucu.Sekiller(d.Database, _yeni));
            _panel!.KomutBitti(ad, tamam, sekiller, _yeni.Count > 0);
        });
        _yeni.Clear();
    }

    void NesneEklendi(object? s, Autodesk.AutoCAD.DatabaseServices.ObjectEventArgs e)
    {
        // Çok sık çağrılır: yalnızca kimliği not et
        if (_panel != null && _yeni.Count < 2000 && e.DBObject is Autodesk.AutoCAD.DatabaseServices.Entity x) _yeni.Add(x.ObjectId);
    }

    // ---------- Komut satırı istemleri ----------

    /// <summary>AutoCAD her soru sorduğunda Türkçesini panele yazar.</summary>
    void IstemleriBagla(Autodesk.AutoCAD.EditorInput.Editor ed)
    {
        ed.PromptingForPoint += (_, e) => Istem(e.Options);
        ed.PromptingForCorner += (_, e) => Istem(e.Options);
        ed.PromptingForDistance += (_, e) => Istem(e.Options);
        ed.PromptingForAngle += (_, e) => Istem(e.Options);
        ed.PromptingForDouble += (_, e) => Istem(e.Options);
        ed.PromptingForInteger += (_, e) => Istem(e.Options);
        ed.PromptingForString += (_, e) => Istem(e.Options);
        ed.PromptingForKeyword += (_, e) => Istem(e.Options);
        ed.PromptingForEntity += (_, e) => Istem(e.Options);
        ed.PromptingForNestedEntity += (_, e) => Istem(e.Options);
        ed.PromptingForSelection += (_, e) => Panelde("seçim istemi", () =>
            IstemYaz(string.IsNullOrWhiteSpace(e.Options.MessageForAdding) ? "Select objects:" : e.Options.MessageForAdding, Kelimeler(e.Options.Keywords)));
    }

    void Istem(Autodesk.AutoCAD.EditorInput.PromptOptions o) => Panelde("istem", () => IstemYaz(o.Message, Kelimeler(o.Keywords)));

    static List<string> Kelimeler(Autodesk.AutoCAD.EditorInput.KeywordCollection? k)
    {
        var l = new List<string>();
        if (k != null) foreach (Autodesk.AutoCAD.EditorInput.Keyword x in k) if (x.Visible && x.Enabled) l.Add(string.IsNullOrEmpty(x.DisplayName) ? x.LocalName : x.DisplayName);
        return l;
    }

    void IstemYaz(string? mesaj, List<string> kelimeler)
    {
        if (string.IsNullOrWhiteSpace(mesaj) || mesaj == _sonIstem) { _istemGeldi |= mesaj == _sonIstem && mesaj?.Length > 0; return; }
        _istemGeldi = true; _sonIstem = mesaj;
        if (!_panel!.IstemGeldi(mesaj, kelimeler)) Gunluk.Yaz("Çevrilmeyen istem: " + IstemCevirici.Govde(mesaj));
    }

    void Panelde(string yer, Action a) => Gunluk.Guvenli(yer, () => { if (_panel != null && _palet is { Visible: true }) a(); });

    // AutoCAD boştayken: ilk açılış, şerit düğmesi, seçim bilgisi
    void Bosta(object? s, EventArgs e)
    {
        // Çalışma alanı değişince şerit yeniden kurulur ve düğme silinir; ara sıra yerinde mi diye bak
        if ((DateTime.UtcNow - _seritKontrol).TotalSeconds > 3) { _seritKontrol = DateTime.UtcNow; Gunluk.Guvenli("şerit düğmesi", SeritDugmesiEkle); }
        if (_ilkAcilisBekliyor && AcApp.DocumentManager.MdiActiveDocument != null)
        {
            _ilkAcilisBekliyor = false;
            Gunluk.Guvenli("panel açılışı", PaneliAc);
        }
        if (_palet is { Visible: true } && _panel != null && (DateTime.UtcNow - _nabiz).TotalMilliseconds > 400)
        {
            _nabiz = DateTime.UtcNow;
            Gunluk.Guvenli("nabız", _panel.Nabiz);
            // Bitiş haberi kaçmışsa (panel kapalıyken ya da çizim kapanınca) "Çalışan komut" yazısı takılı kalmasın
            if (_panel.KomutCalisiyor || _ic.Count > 0) Gunluk.Guvenli("komut durumu", () =>
            {
                if (AcApp.DocumentManager.MdiActiveDocument != null && Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE")) != 0) return;
                _ic.Clear(); _panel.KomutlariSifirla();
            });
            // İstem olayı gelmeyen komutlarda komut satırının son yazısına bak
            if (!_istemGeldi && _panel.KomutCalisiyor && (DateTime.UtcNow - _komutBasi).TotalMilliseconds > 300)
                Gunluk.Guvenli("son istem", () =>
                {
                    var m = AcApp.GetSystemVariable("LASTPROMPT") as string ?? "";
                    if (m.Contains(':') && m != _sonIstem) { _sonIstem = m; _panel.IstemGeldi(m); }
                });
        }
        if (_secimDegisti && _palet is { Visible: true }) { _secimDegisti = false; Gunluk.Guvenli("seçim", SecimiOku); }
    }

    void SecimiOku()
    {
        var turler = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
        string yazi = "";
        if (ed != null)
        {
            var r = ed.SelectImplied();
            if (r.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.OK)
                foreach (var id in r.Value.GetObjectIds())
                {
                    if (r.Value.Count == 1) yazi = CizimOkuyucu.Yazi(ed.Document.Database, id);
                    var ad = id.ObjectClass?.DxfName ?? "";
                    if (ad.Length > 0) turler[ad] = turler.GetValueOrDefault(ad) + 1;
                }
        }
        _panel?.SecimDegisti(turler, yazi);
    }

    // ---------- Şerit düğmesi ----------

    void SeritDugmesiEkle()
    {
        var serit = ComponentManager.Ribbon;
        if (serit == null || serit.FindTab(SekmeKimligi) != null) return;
        var kaynak = new RibbonPanelSource { Title = "AutoCAD Asistan" };
        kaynak.Items.Add(new RibbonButton
        {
            Text = "Asistan\npaneli", ShowText = true, ShowImage = true, Size = RibbonItemSize.Large, Orientation = Orientation.Vertical,
            LargeImage = Simge(32), Image = Simge(16), Id = "ClaudeAsistanAc",
            CommandHandler = new Is(AcKapat),
            ToolTip = new RibbonToolTip { Title = "AutoCAD Asistan", Content = "Türkçe rehber panelini açar ya da kapatır. Komut satırına ASISTAN yazmak da aynı işi yapar.", IsHelpEnabled = false },
        });
        var sekme = new RibbonTab { Title = "Asistan", Id = SekmeKimligi };
        sekme.Panels.Add(new Autodesk.Windows.RibbonPanel { Source = kaynak });
        serit.Tabs.Add(sekme);
    }

    static ImageSource Simge(double b)
    {
        // Konuşma balonu içinde çizgi ve nokta: "çizim hakkında soru"
        var mavi = new SolidColorBrush(Color.FromRgb(0x0B, 0x76, 0xB0)); mavi.Freeze();
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 32, 32))));
        g.Children.Add(new GeometryDrawing(mavi, null, Geometry.Parse("M4,3 H28 A2,2 0 0 1 30,5 V21 A2,2 0 0 1 28,23 H15 L8,29 V23 H4 A2,2 0 0 1 2,21 V5 A2,2 0 0 1 4,3 Z")));
        g.Children.Add(new GeometryDrawing(null, new Pen(Brushes.White, 2.2), Geometry.Parse("M8,18 L17,8 L24,18")));
        g.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(17, 8), 2.4, 2.4)));
        g.Freeze();
        var v = new DrawingVisual();
        using (var c = v.RenderOpen()) { c.PushTransform(new ScaleTransform(b / 32, b / 32)); c.DrawDrawing(g); }
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)b, (int)b, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v); bmp.Freeze();
        return bmp;
    }

    sealed class Is(Action a) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => Gunluk.Guvenli("şerit düğmesi", a);
    }
}

/// <summary>Panelin isteklerini AutoCAD'e iletir.</summary>
sealed class CadBaglantisi(BilgiBankasi bilgi) : IAutoCad
{
    public string KomutBaslat(string komut)
    {
        if (AcApp.DocumentManager.MdiActiveDocument == null) return "Önce bir çizim aç: Ctrl+N'ye bas ya da Start sekmesinde New düğmesine tıkla.";
        Gunluk.Guvenli("komut başlat " + komut, () => Gonder(komut));
        return "";
    }

    static void Gonder(string komut)
    {
        var d = AcApp.DocumentManager.MdiActiveDocument;
        // Çalışan komut varsa önce iptal et. Yoksa Esc gönderme: Esc seçimi de bırakır.
        bool mesgul = Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE")) != 0;
        Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
        d.SendStringToExecute((mesgul ? "\x03\x03" : "") + "_" + komut + " ", true, false, true);   // "_." değil: nokta, LISP ile yazılmış komutları (BURST, FLATTEN) bulamaz
    }

    public CizimVerisi? CizimiOku() { try { return CizimOkuyucu.Oku(); } catch (System.Exception e) { Gunluk.Yaz("Çizim okunamadı", e); return null; } }

    public string YereGit(Yer yer)
    {
        string m = "";
        Gunluk.Guvenli("yere git", () =>
        {
            if (!CizimOkuyucu.Git(yer)) { m = "Bu sonuç başka bir çizime ait. \"Yeniden kontrol et\" düğmesine bas."; return; }
            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
        });
        return m;
    }   // Delete tuşu panele değil çizime gitsin

    public bool KatmanVar(string ad) { try { return CizimOkuyucu.KatmanVar(ad); } catch { return false; } }

    public void SecenekGonder(string yazi) => Gunluk.Guvenli("seçenek", () =>
    {
        var d = AcApp.DocumentManager.MdiActiveDocument;
        if (d == null || Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE")) == 0) return;
        Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
        d.SendStringToExecute(yazi + "\n", true, false, true);
    });

    public object? DegiskenOku(string ad) { try { return AcApp.GetSystemVariable(ad); } catch { return null; } }

    public void GunlukKlasoruAc() => Gunluk.Guvenli("klasör aç", () =>
    {
        Directory.CreateDirectory(Ayarlar.Klasor);
        Process.Start(new ProcessStartInfo(Ayarlar.Klasor) { UseShellExecute = true });
    });

    public string SeritteGoster(string komut)
    {
        string yedek = $"Şeritte {bilgi.SeritYeri(komut)} bölümüne bak.";
        try
        {
            var serit = ComponentManager.Ribbon;
            if (serit == null) return "Şerit kapalı. RIBBON yazıp Enter'a basarak açabilirsin.";
            var kimlikler = bilgi.MakrolariBul(komut).Select(m => m.Kimlik).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var sekme in serit.Tabs)
            {
                if (!sekme.IsVisible) continue;
                foreach (var panel in sekme.Panels)
                {
                    if (panel.Source == null) continue;
                    bool gizliBolum = false;
                    foreach (var ust in panel.Source.Items)
                    {
                        if (ust is RibbonPanelBreak) { gizliBolum = true; continue; }
                        if (Bul(ust, kimlikler) is not { } bulunan) continue;
                        serit.ActiveTab = sekme;
                        string ad = (panel.Source.Title ?? "").Replace('\n', ' ').Trim();
                        if (gizliBolum) return $"{sekme.Title} sekmesindeki {ad} panelinin alt yazısındaki küçük oka bas; düğme orada açılır.";
                        Isaretci.Goster(serit, bulunan);
                        return $"{sekme.Title} sekmesi, {ad} paneli. Düğme mavi çerçeveyle işaretlendi." +
                               (bulunan is RibbonListButton ? " Altındaki küçük ok diğer seçenekleri açar." : "");
                    }
                }
            }
        }
        catch (System.Exception e) { Gunluk.Yaz("Şeritte gösterme: " + komut, e); }
        return yedek;
    }

    // Aranan düğmeyi, ekranda görünen en dıştaki öğeyle döndürür (açılır düğmenin kendisi gibi)
    static RibbonItem? Bul(RibbonItem oge, HashSet<string> kimlikler)
    {
        if (oge is Autodesk.AutoCAD.Ribbon.RibbonCommandButton b && b.MenuMacroId is { } m && kimlikler.Contains(m)) return oge;
        if (oge is RibbonListButton l) return l.Items.Any(x => Bul(x, kimlikler) != null) ? l : null;
        if (oge is RibbonRowPanel r)
            foreach (var x in r.Source?.Items ?? r.Items)
                if (Bul(x, kimlikler) is { } y) return y;
        return null;
    }
}
