using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutocadAsistan;

/// <summary>Çizimi AutoCAD'den okuyup sade nesnelere çevirir. Hiçbir şeyi değiştirmez.</summary>
static class CizimOkuyucu
{
    const int EnCok = 60000;
    static WeakReference<Document>? _okunan;             // son denetlenen çizim

    static double Sayi(string ad) { try { return Convert.ToDouble(AcApp.GetSystemVariable(ad)); } catch { return 0; } }

    public static CizimVerisi? Oku()
    {
        var doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc == null) return null;
        _okunan = new(doc);
        var db = doc.Database;
        var c = new CizimVerisi { Birim = (int)db.Insunits, Kayitli = Sayi("DWGTITLED") != 0 };
        using var t = db.TransactionManager.StartOpenCloseTransaction();
        var bt = (BlockTable)t.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)t.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        foreach (ObjectId id in ms)
        {
            if (c.Nesneler.Count >= EnCok) { c.Kesildi = true; break; }
            try { if (t.GetObject(id, OpenMode.ForRead) is Entity e && Cevir(e, t) is { } n) c.Nesneler.Add(n); }
            catch (System.Exception h) { Gunluk.Yaz("Nesne okunamadı: " + id.ObjectClass?.DxfName, h); }
        }
        var d = (DBDictionary)t.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        foreach (DBDictionaryEntry g in d)
        {
            try
            {
                var l = (Layout)t.GetObject(g.Value, OpenMode.ForRead);
                if (l.ModelType) continue;
                var ps = (BlockTableRecord)t.GetObject(l.BlockTableRecordId, OpenMode.ForRead);
                bool ilk = true, kilitsiz = false;
                foreach (ObjectId id in ps)
                {
                    if (t.GetObject(id, OpenMode.ForRead) is not Viewport v) continue;
                    if (ilk) { ilk = false; continue; }      // ilki kâğıdın kendisidir
                    if (!v.Locked && v.On) kilitsiz = true;
                }
                if (kilitsiz) c.KilitsizPaftalar.Add(l.LayoutName);
            }
            catch (System.Exception h) { Gunluk.Yaz("Pafta okunamadı", h); }
        }
        return c;
    }

    static Nesne? Cevir(Entity e, Transaction t)
    {
        var n = new Nesne { Kimlik = e.ObjectId.Handle.Value, Tur = e.ObjectId.ObjectClass?.DxfName ?? "", Katman = e.Layer, RenkKatmandan = e.ColorIndex == 256 };
        switch (e)
        {
            case Line l:
                double dz = Math.Abs(l.EndPoint.Z - l.StartPoint.Z), plan = Math.Sqrt(Math.Pow(l.EndPoint.X - l.StartPoint.X, 2) + Math.Pow(l.EndPoint.Y - l.StartPoint.Y, 2));
                n.Z = l.StartPoint.Z; n.Yuksekte = Z(l.StartPoint.Z) || Z(l.EndPoint.Z);
                if (dz > 1e-6 && dz > plan * 0.01) break;    // 3B çizgi: plan denetimine girmesin, düşey çizgi "boyu sıfır" sanılmasın
                n.Noktalar.Add((l.StartPoint.X, l.StartPoint.Y)); n.Noktalar.Add((l.EndPoint.X, l.EndPoint.Y)); break;
            case Polyline p:
                n.Kapali = p.Closed; n.DuzParcali = !p.HasBulges; n.Z = p.Elevation; n.Yuksekte = Z(p.Elevation);
                if (Math.Abs(p.Normal.Z) < 0.999) break;     // eğik düzlemde: planda karşılaştırılamaz
                if (p.HasBulges) for (int i = 0; i < p.NumberOfVertices; i++) n.Yaylar.Add(p.GetBulgeAt(i) * Math.Sign(p.Normal.Z));
                for (int i = 0; i < p.NumberOfVertices; i++) { var q = p.GetPoint3dAt(i); n.Noktalar.Add((q.X, q.Y)); }
                break;
            case Arc a: n.Noktalar.Add((a.StartPoint.X, a.StartPoint.Y)); n.Noktalar.Add((a.EndPoint.X, a.EndPoint.Y)); n.Z = a.Center.Z; n.Yuksekte = Z(a.Center.Z);
                n.Imza = Yuvarla(a.Center.X, a.Center.Y, a.Radius, a.StartAngle, a.EndAngle); break;
            case Circle r: n.Noktalar.Add((r.Center.X, r.Center.Y)); n.Yaricap = r.Radius; n.Z = r.Center.Z; n.Yuksekte = Z(r.Center.Z); break;
            case BlockReference r: n.Noktalar.Add((r.Position.X, r.Position.Y)); n.Z = r.Position.Z; n.Imza = r.Name + "|" + Yuvarla(r.Rotation, r.ScaleFactors.X, r.ScaleFactors.Y); break;
            case Dimension d:
                n.Tur = "DIMENSION"; n.Metin = d.DimensionText ?? "";
                n.OlcuElle = n.Metin.Trim().Length > 0 && !n.Metin.Contains("<>") && n.Metin.Any(char.IsDigit);
                break;
            case DBText x: n.Metin = x.TextString; n.ShxFont = Shx(x.TextStyleId, t); n.Imza = x.TextString + "|" + Yuvarla(x.Position.X, x.Position.Y, x.Rotation, x.Height); break;
            case MText x: n.Metin = x.Text; n.ShxFont = Shx(x.TextStyleId, t) && !x.Contents.Contains("\\f", StringComparison.OrdinalIgnoreCase); n.Imza = x.Contents + "|" + Yuvarla(x.Location.X, x.Location.Y, x.Rotation, x.TextHeight); break;
        }
        try { var k = e.GeometricExtents; (n.MinX, n.MinY, n.MaxX, n.MaxY) = (k.MinPoint.X, k.MinPoint.Y, k.MaxPoint.X, k.MaxPoint.Y); }
        catch { if (n.Noktalar.Count == 0) return null; n.MinX = n.Noktalar.Min(p => p.x); n.MaxX = n.Noktalar.Max(p => p.x); n.MinY = n.Noktalar.Min(p => p.y); n.MaxY = n.Noktalar.Max(p => p.y); }
        return n;
    }

    static string Yuvarla(params double[] v) => string.Join(",", v.Select(x => (Math.Round(x, 4) + 0.0).ToString("R", System.Globalization.CultureInfo.InvariantCulture)));

    static bool Z(double z) => Math.Abs(z) > 1e-6;

    static bool Shx(ObjectId stil, Transaction t)
    {
        if (stil.IsNull || t.GetObject(stil, OpenMode.ForRead) is not TextStyleTableRecord s) return false;
        return string.IsNullOrEmpty(s.Font.TypeFace) && s.FileName.EndsWith(".shx", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Bir komutun çizime eklediği nesnelerin ölçüleri (ders kontrolü için).</summary>
    public static List<Sekil> Sekiller(Database db, IEnumerable<ObjectId> kimlikler)
    {
        var l = new List<Sekil>();
        using var t = db.TransactionManager.StartOpenCloseTransaction();
        foreach (var id in kimlikler.Distinct().Take(500))
        {
            if (id.IsNull || id.IsErased || !id.IsValid) continue;
            if (t.GetObject(id, OpenMode.ForRead) is not Entity e || e.OwnerId != db.CurrentSpaceId) continue;
            var tur = e is Dimension ? "DIMENSION" : id.ObjectClass?.DxfName ?? "";
            switch (e)
            {
                case Line c: l.Add(new Sekil(tur, e.Layer, Uzunluk: c.Length)); break;
                case Circle c: l.Add(new Sekil(tur, e.Layer, Yaricap: c.Radius)); break;
                case Polyline p: l.Add(Coklu(p, tur)); break;
                default: l.Add(new Sekil(tur, e.Layer)); break;
            }
        }
        return l;
    }

    static Sekil Coklu(Polyline p, string tur)
    {
        double b = p.Length;
        // DONUT: iki yarım yaydan oluşan kapalı, kalınlıklı polyline
        if (p is { Closed: true, NumberOfVertices: 2 } && p.HasBulges)
            return new Sekil(tur, p.Layer, Uzunluk: b, DisCap: p.GetPoint2dAt(0).GetDistanceTo(p.GetPoint2dAt(1)) + p.GetStartWidthAt(0));
        if (p is { Closed: true, NumberOfVertices: 4 } && !p.HasBulges)
        {
            Vector2d K(int i) => p.GetPoint2dAt((i + 1) % 4) - p.GetPoint2dAt(i);
            Vector2d a = K(0), c = K(1), d = K(2);
            bool dik = a.Length > 0 && c.Length > 0 && Math.Abs(a.DotProduct(c)) < 1e-6 * a.Length * c.Length && Math.Abs(a.Length - d.Length) < 1e-6 * a.Length;
            if (dik) return new Sekil(tur, p.Layer, Uzunluk: b, En: a.Length, Boy: c.Length, Dikdortgen: true);
        }
        return new Sekil(tur, p.Layer, Uzunluk: b);
    }

    /// <summary>Tek bir yazı seçiliyse içeriği.</summary>
    public static string Yazi(Database db, ObjectId id)
    {
        using var t = db.TransactionManager.StartOpenCloseTransaction();
        return t.GetObject(id, OpenMode.ForRead) switch
        {
            DBText x => x.TextString,
            MText x => x.Text,
            MLeader { ContentType: ContentType.MTextContent } x => x.MText?.Text ?? "",
            _ => "",
        };
    }

    public static bool KatmanVar(string ad)
    {
        var db = AcApp.DocumentManager.MdiActiveDocument?.Database;
        if (db == null) return false;
        using var t = db.TransactionManager.StartOpenCloseTransaction();
        return ((LayerTable)t.GetObject(db.LayerTableId, OpenMode.ForRead)).Has(ad);
    }

    /// <summary>Verilen bölgeye yaklaşır ve nesneleri seçer. Açık çizim denetlenen çizim değilse dokunmaz, false döndürür:
    /// kimlikler her dosyada baştan başlar, başka çizimde ilgisiz nesneler seçilirdi.</summary>
    public static bool Git(Yer y)
    {
        var doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc == null || _okunan == null || !_okunan.TryGetTarget(out var kaynak) || kaynak != doc) return false;
        var ed = doc.Editor; var db = doc.Database;
        using (doc.LockDocument())
        {
            // Denetim Model alanına bakar; paftadaysa Model'e geç
            if (!db.TileMode) AcApp.SetSystemVariable("TILEMODE", 1);
            using var g = ed.GetCurrentView();
            var m = Matrix3d.PlaneToWorld(g.ViewDirection);
            m = Matrix3d.Displacement(g.Target - Point3d.Origin) * m;
            m = Matrix3d.Rotation(-g.ViewTwist, g.ViewDirection, g.Target) * m;
            var k = new Extents3d(new Point3d(y.X1, y.Y1, 0), new Point3d(Math.Max(y.X2, y.X1 + 1e-9), Math.Max(y.Y2, y.Y1 + 1e-9), 0));
            k.TransformBy(m.Inverse());
            double en = k.MaxPoint.X - k.MinPoint.X, boy = k.MaxPoint.Y - k.MinPoint.Y, oran = g.Width / g.Height;
            boy = Math.Max(boy, en / oran) * 1.25;
            if (boy < 1e-6)                                  // nokta gibi boyutsuz nesne: ortala, makul bir yükseklik kullan
            {
                double tum = db.Extmax.Y - db.Extmin.Y;
                boy = tum > 0 && tum < 1e15 ? tum * 0.05 : g.Height;
            }
            g.Height = boy; g.Width = boy * oran;
            g.CenterPoint = new Point2d((k.MinPoint.X + k.MaxPoint.X) / 2, (k.MinPoint.Y + k.MaxPoint.Y) / 2);
            ed.SetCurrentView(g);
        }
        var ids = new List<ObjectId>();
        foreach (var h in y.Kimlikler) if (db.TryGetObjectId(new Handle(h), out var id) && !id.IsErased) ids.Add(id);
        ed.SetImpliedSelection(ids.ToArray());
        ed.UpdateScreen();
        return true;
    }
}
