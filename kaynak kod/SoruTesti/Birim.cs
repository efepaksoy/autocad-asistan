using AutocadAsistan;
static class Birim
{
    static int ok, hata;
    static void Onay(bool k, string ad) { if (k) ok++; else { hata++; Console.WriteLine("HATA " + ad); } }

    public static void Calis(BilgiBankasi b)
    {
        // ---------- İstem çevirisi (gerçek AutoCAD metinleriyle)
        void I(string komut, string mesaj, string beklenen, string secenek = "", string varsayilan = "")
        {
            var c = b.Istemler.Cevir(komut, mesaj);
            Onay(c != null && c.Metin.Contains(beklenen), $"{komut}: {mesaj} → {c?.Metin ?? "YOK"}");
            if (secenek != "") Onay(c != null && string.Join(" ", c.Secenekler.Select(x => x.Yaz)) == secenek, $"  seçenekler {mesaj} → {string.Join(" ", c?.Secenekler.Select(x => x.Yaz) ?? new string[0])}");
            if (varsayilan != "") Onay(c?.Varsayilan == varsayilan, $"  varsayılan {mesaj} → '{c?.Varsayilan}'");
        }
        I("LINE", "\nSpecify first point: ", "Başlangıç noktasına");
        I("LINE", "\nSpecify next point or [Close/Undo]: ", "uzunluğu yazıp", "C U");
        I("LINE", "\nSpecify next point or [eXit/Undo]: ", "uzunluğu yazıp", "X U");
        I("PLINE", "\nCurrent line-width is 0.0000\nSpecify next point or [Arc/Halfwidth/Length/Undo/Width]: ", "Sonraki köşeyi", "A H L U W");
        I("CIRCLE", "Specify center point for circle or [3P/2P/Ttr (tan tan radius)]: ", "merkezine", "3P 2P T");
        I("CIRCLE", "Specify radius of circle or [Diameter] <50.0000>: ", "Yarıçapı", "D", "50.0000");
        I("RECTANG", "Specify first corner point or [Chamfer/Elevation/Fillet/Thickness/Width]: ", "İlk köşeye", "C E F T W");
        I("RECTANG", "Specify other corner point or [Area/Dimensions/Rotation]: ", "25,50", "A D R");
        I("MOVE", "Specify base point or [Displacement] <Displacement>: ", "tutacağın", "D");
        I("ROTATE", "Specify base point: ", "Dönme merkezine");
        I("SCALE", "Specify base point: ", "yerinde kalacak");
        I("SCALE", "Specify scale factor or [Copy/Reference]: ", "Çarpanı", "C R");
        I("MOVE", "Specify second point or <use first point as displacement>: ", "Yeni yere");
        I("COPY", "Specify second point or [Array/Exit/Undo] <Exit>: ", "Kopyanın yerine", "A E U", "bitir");
        I("TRIM", "Select object to trim or shift-select to extend or\n[cuTting edges/Crossing/mOde/Project/eRase/Undo]: ", "Silinecek parçanın", "T C O P R U");
        I("EXTEND", "Select object to extend or shift-select to trim or\n[Boundary edges/Crossing/mOde/Project/Undo]: ", "ucuna yakın", "B C O P U");
        I("FILLET", "Select first object or [Undo/Polyline/Radius/Trim/Multiple]: ", "ilk çizgiye", "U P R T M");
        I("FILLET", "Select second object or shift-select to apply corner or [Radius]: ", "Shift", "R");
        I("OFFSET", "Specify offset distance or [Through/Erase/Layer] <20.0000>: ", "Öteleme", "T E L", "20.0000");
        I("OFFSET", "Specify point on side to offset or [Exit/Multiple/Undo] <Exit>: ", "hangi tarafta", "E M U");
        I("OFFSET", "Select object to offset or [Exit/Undo] <Exit>: ", "Ötelenecek", "E U");
        I("HATCH", "Pick internal point or [Select objects/Undo/seTtings]: ", "kapalı alanın", "S U T");
        I("MIRROR", "Erase source objects? [Yes/No] <No>: ", "Asıl nesne", "Y N", "hayır");
        I("DIMLINEAR", "Specify first extension line origin or <select object>: ", "başlayacağı", "", "nesne seç");
        I("DIMCONTINUE", "Specify second extension line origin or [Select/Undo] <Select>: ", "sıradaki", "S U");
        I("DIMLINEAR", "Specify dimension line location or\n[Mtext/Text/Angle/Horizontal/Vertical/Rotated]: ", "duracağı yere", "M T A H V R");
        I("DONUT", "Specify inside diameter of donut <0.5000>: ", "İç çapı", "", "0.5000");
        I("ERASE", "Select objects: ", "Nesneleri seç");
        I("LTSCALE", "Enter new linetype scale factor <1.0000>: ", "ölçeğini", "", "1.0000");
        I("SAVETIME", "Enter new value for SAVETIME <10>: ", "Yeni değeri", "", "10");
        I("ARC", "Specify end point of arc (hold Ctrl to switch direction) or [Angle/chord Length/Radius]: ", "bitişine");
        Onay(b.Istemler.Cevir("X", "Bilinmeyen bir şey: ") == null, "bilinmeyen istem null");
        // Kapsam: AutoCAD'in kendi kaynaklarındaki yaygın istemler
        // ---------- Donatı
        string D(string s) => Donati.Coz(s) is { } k ? string.Join(" | ", k.Adimlar.Concat(k.Ipuclari)) : "YOK";
        void DB(string s, params string[] var) { var r = D(s); foreach (var v in var) Onay(v == "YOK" ? r == "YOK" : r.Contains(v), $"donatı '{s}' '{v}' içermiyor → {r}"); }
        DB("8Ø16", "8 adet, 16 mm", "16,08 cm²", "12,64 kg");
        DB("4%%c16", "4 adet, 16 mm", "8,04 cm²"); DB("4ø14 ne demek", "6,16 cm²"); DB("4 fi 16", "8,04"); DB("6q12", "6,79");
        DB("Ø8/20/10", "uçlarında 10 cm, ortasında 20 cm", "sarılma"); DB("%%c8/10/20", "uçlarında 10 cm, ortasında 20 cm");
        DB("Ø10/15", "15 cm arayla", "5,24 cm²/m"); DB("4Ø16+2Ø14", "Hepsinin toplam alanı: 11,12 cm²");
        DB("S101 30/60 10Ø16", "kolon", "30 x 60", "%1,12", "uygun"); DB("S101 (30/60) 8Ø16", "%0,89", "altında");
        DB("K101 25/50", "genişlik 25 cm, yükseklik 50 cm", "1. kat, 01"); DB("S205", "2. kat, 05"); DB("D101 d=15", "döşeme", "15 cm");
        DB("C30/37", "30 MPa", "37 MPa"); DB("B420C", "420", "süneklik"); DB("+3.00", "3.00 m üstünde"); DB("-1.50", "altında"); DB("±0.00", "sıfır kotu");
        DB("3Ø16 L=450", "450 cm"); DB("T1 150/150/50", "150 x 150", "kalınlık 50"); DB("S420", "donatı çeliği");
        foreach (var y in new[] { "bu line ı kesmek istiyorum", "25x50 kolon çizmek istiyorum", "1/50 ölçekli çıktı", "SALON", "3 boyutlu çizim", "çizgiyi 5 parçaya böl", "90 derece döndür", "Layout1", "A3 kağıt", "2 kat büyüt", "kolon çizmek", "500", "ölçü 3.50 yazıyor", "k", "F8", "D", "P 3", "dosyayı 2010 sürümüne kaydet", "S", "yatak odası 12.50 m2" }) DB(y, "YOK");

        // ---------- Çizim denetimi
        long id = 0;
        Nesne L(double x1, double y1, double x2, double y2, string k = "AKS") => new() { Kimlik = ++id, Tur = "LINE", Katman = k, Noktalar = { (x1, y1), (x2, y2) }, MinX = Math.Min(x1, x2), MaxX = Math.Max(x1, x2), MinY = Math.Min(y1, y2), MaxY = Math.Max(y1, y2) };
        CizimVerisi C(params Nesne[] n) => new() { Nesneler = n.ToList(), Birim = 5 };
        bool Var(CizimVerisi c, string s) => Denetim.Yap(c).bulgular.Any(x => x.Baslik.Contains(s));
        int Say(CizimVerisi c, string s) => Denetim.Yap(c).bulgular.FirstOrDefault(x => x.Baslik.Contains(s))?.Yerler.Count ?? 0;
        var temizOda = C(L(0, 0, 400, 0), L(400, 0, 400, 300), L(400, 300, 0, 300), L(0, 300, 0, 0));
        Onay(Denetim.Yap(temizOda).bulgular.Count == 0, "temiz oda sorunsuz: " + string.Join("; ", Denetim.Yap(temizOda).bulgular.Select(x => x.Baslik)));
        Onay(Say(C(L(0, 0, 400, 0), L(400, 0, 400, 300), L(400, 300, 0, 300), L(0, 299, 0, 0)), "birleşmiyor") == 1, "1 cm köşe boşluğu bir kez bulunur");
        Onay(Say(C(L(0, 0, 400, 0), L(200, 0.8, 200, 300), L(0, 0, 0, 300)), "birleşmiyor") == 1, "duvara değmeyen çizgi bulunur");
        Onay(!Var(C(L(0, 0, 400, 0), L(200, 0, 200, 300)), "birleşmiyor"), "T birleşimi boşluk sayılmaz");
        Onay(!Var(C(L(-50, 0, 1050, 0), L(-50, 400, 1050, 400), L(0, -50, 0, 450), L(500, -50, 500, 450), L(1000, -50, 1000, 450)), "birleşmiyor"), "aks ızgarası boşluk sayılmaz");
        Onay(Say(C(L(0, 0, 400, 2), L(0, 100, 400, 100)), "neredeyse yatay") == 1, "hafif eğik çizgi bulunur");
        Onay(!Var(C(L(0, 0, 400, 200), L(0, 100, 400, 100)), "neredeyse yatay"), "gerçek eğik çizgi hata değil");
        Onay(Say(C(L(0, 0, 400, 0), L(400, 0, 0, 0), L(0, 50, 400, 50)), "tam üstünde") == 1, "ters yönlü kopya bulunur");
        Onay(Var(C(L(0, 0, 400, 0), new Nesne { Kimlik = 99, Tur = "DIMENSION", Katman = "OLCU", OlcuElle = true }), "elle değiştirilmiş"), "elle yazılmış ölçü");
        var sifir = C(Enumerable.Range(0, 10).Select(i => L(0, i * 50, 400, i * 50, "0")).ToArray()); Onay(Var(sifir, "Her şey 0 katmanında"), "0 katmanı");
        var uzak = C(Enumerable.Range(0, 30).Select(i => L(0, i * 50, 400, i * 50)).Append(L(900000, 900000, 900400, 900000)).ToArray()); Onay(Say(uzak, "uzakta kalmış") == 1, "uzak nesne");
        Onay(!Var(C(Enumerable.Range(0, 40).Select(i => L(i * 500, 0, i * 500 + 400, 0)).ToArray()), "uzakta"), "uzun sıra uzak sayılmaz");
        Onay(Var(new CizimVerisi { Nesneler = temizOda.Nesneler, Birim = 1 }, "inç"), "inç birimi");
        Onay(Var(new CizimVerisi { Nesneler = temizOda.Nesneler, Birim = 5, Kayitli = false }, "kaydedilmemiş"), "kaydedilmemiş");
        // Metre ile çizilmiş aynı oda da aynı sonucu vermeli
        Onay(Say(C(L(0, 0, 4, 0), L(4, 0, 4, 3), L(4, 3, 0, 3), L(0, 2.99, 0, 0)), "birleşmiyor") == 1, "metreyle çizimde de boşluk bulunur");
        var rnd = new Random(1); var buyuk = new List<Nesne>(); for (int i = 0; i < 50000; i++) { double x = rnd.Next(100000), y = rnd.Next(100000); buyuk.Add(rnd.Next(2) == 0 ? L(x, y, x + 300, y) : L(x, y, x, y + 300)); }
        var sw = System.Diagnostics.Stopwatch.StartNew(); Denetim.Yap(C(buyuk.ToArray())); Console.WriteLine($"50.000 nesnelik çizim denetimi: {sw.ElapsedMilliseconds} ms"); Onay(sw.ElapsedMilliseconds < 6000, "büyük çizim hızı");

        // ---------- Ders ölçü kontrolü
        var kat = new HashSet<string> { "AKS", "KOLON" }; bool K(string s) => kat.Contains(s);
        Sekil Dk(double e, double y, string k = "KOLON") => new("LWPOLYLINE", k, En: e, Boy: y, Dikdortgen: true, Uzunluk: 2 * (e + y));
        Onay(DersKontrol.Bak("dikdörtgen 25 50", new[] { Dk(25, 50) }, K) == null, "doğru dikdörtgen"); Onay(DersKontrol.Bak("dikdörtgen 25 50", new[] { Dk(50, 25) }, K) == null, "yan yatmış dikdörtgen de olur");
        Onay(DersKontrol.Bak("dikdörtgen 25 50", new[] { Dk(25, 55) }, K)?.Contains("25 x 55") == true, "yanlış dikdörtgen söylenir");
        Onay(DersKontrol.Bak("dikdörtgen 30 60; katman KOLON", new[] { Dk(30, 60, "0") }, K)?.Contains("0 katmanında") == true, "yanlış katman söylenir");
        Onay(DersKontrol.Bak("çizgi 500", new[] { new Sekil("LINE", "0", 480) }, K)?.Contains("480") == true, "yanlış boy"); Onay(DersKontrol.Bak("katmanvar AKS KIRIS", Array.Empty<Sekil>(), K)?.Contains("KIRIS") == true, "eksik katman");
        Onay(DersKontrol.Bak("halka 1.6; adet 4", new[] { new Sekil("LWPOLYLINE", "0", DisCap: 1.6) }, K)?.Contains("en az 4") == true, "eksik adet"); Onay(DersKontrol.Bak("ölçü", Array.Empty<Sekil>(), K) != null, "ölçü yoksa uyarı"); Onay(DersKontrol.Bak("", Array.Empty<Sekil>(), K) == null, "şartsız adım");
        foreach (var d in b.Dersler) foreach (var a in d.Adimlar) { try { DersKontrol.Bak(a.Kontrol, new[] { new Sekil("X", "0") }, _ => true); } catch (Exception e) { Onay(false, d.Ad + ": " + a.Kontrol + " " + e.Message); } foreach (var k in a.Komutlar) Onay(k is "U" or "UNDO" or "MREDO" or "BHATCH" or "QNEW" || b.KomutBul(k) != null, "ders komutu " + k); }
        Console.WriteLine($"{ok} denetim geçti, {hata} hata");
    }
}
