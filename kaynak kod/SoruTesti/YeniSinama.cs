using System.Net;
using System.Text;
using AutocadAsistan;

/// <summary>1.3 ile gelen düzeltme ve özelliklerin sınamaları.</summary>
static class YeniSinama
{
    static int ok, hata;
    static void Onay(bool k, string ad) { if (k) ok++; else { hata++; Console.WriteLine("HATA " + ad); } }

    public static async Task Calis(BilgiBankasi b, Motor m)
    {
        // ---------- Donatı
        string D(string s) => Donati.Coz(s) is { } k ? string.Join(" | ", k.Adimlar.Concat(k.Ipuclari)) : "YOK";
        void Var(string s, params string[] v) { var r = D(s); foreach (var x in v) Onay(r.Contains(x), $"donatı '{s}' '{x}' içermeli → {r}"); }
        void Yok(string s, params string[] v) { var r = D(s); foreach (var x in v) Onay(!r.Contains(x), $"donatı '{s}' '{x}' içermemeli → {r}"); }
        Yok("S101 30/60 Ø8/10", "60 adet"); Yok("D101 Ø8/20", "101 adet"); Yok("D101 d=15 Ø8/20", "15 adet"); Yok("30/60 Ø16", "60 adet"); Yok("S101 40/40 Ø8", "40 adet", "oranı");
        Var("4fi16", "8,04"); Var("S101 30/60 10fi16", "%1,12"); Var("2x4Ø16", "8 adet", "16,08"); Var("30/60 10Ø16", "10 adet"); Var("4Ø16,2Ø14", "4 adet", "2 adet");
        Yok("S101 30/60 8Ø16 S102 40/40 8Ø20", "oranı", "toplam alanı:"); Yok("S101 25/50 4Ø16 K101 25/50 6Ø14", "oranı"); Var("S101 300/600 8Ø16", "30 x 60 cm", "%0,89");
        foreach (var s in new[] { "R25", "R257/257", "R50 çember çiz", "R2018 formatında kaydet" }) Onay(!D(s).Contains("radye"), $"'{s}' radye sayılmaz → {D(s)}");
        Var("S235", "yapı çeliği", "2. katın 35"); Var("3Ø16 L=12.50", "12.50 m"); Var("3Ø16 L=450", "450 cm"); Var("D101 d=12.5", "12.5 cm"); Var("Ø8/15", "3,35"); Var("4Ø16 L=4.50", "4.50 m"); Var("D101 d=0.15", "0.15 m");

        Var("As=8Ø16", "8 adet", "16,08"); Var("As= 8 Ø16", "8 adet"); Yok("d=15Ø8/20", "15 adet"); Yok("L=450 Ø16", "450 adet");

        // ---------- Soru motoru
        Ilk2("katmanı silmek", "LAYDEL"); Ilk2("katmanı silemiyorum", "LAYDEL"); Ilk2("aks katmanını silmek", "LAYDEL"); Ilk2("bloğun içindeki çizgiyi değiştirmek istiyorum", "BEDIT"); Ilk2("S101 silmek", "ERASE"); Ilk2("S101 30/60 taşımak", "MOVE");
        Ilk2("yaptığım iki nesneyi birbirine göre konumlarını ayarlamak", "ALIGN"); Ilk2("iki nesneyi birbirine göre hizalamak", "ALIGN"); Ilk2("nesnenin konumunu ayarlamak", "MOVE"); Ilk2("konumunu değiştirmek", "MOVE"); Ilk2("yazıları hizalamak", "TEXTALIGN"); Ilk2("yazıları alt alta hizalamak", "TEXTALIGN"); Ilk2("metinleri hizalamak", "TEXTALIGN"); Ilk2("nesneyi hizalamak", "ALIGN");
        void Ilk2(string s, string k) => Onay(m.Ara(s) is { Count: > 0 } r && r[0].Kart.Kod == k, $"'{s}' {k} olmalı → {m.Ara(s).FirstOrDefault()?.Kart.Anahtar}");
        foreach (var s in new[] { "C30/37 yazmak", "S101 30/60 yaz", "S101 30/60 çizmek", "D101 d=15 kalınlık", "8Ø16 boy 450" }) Onay(m.Ara(s)[0].Kart.Kod is not ("PLOT" or "LINE" or "LWEIGHT") && !m.Ara(s)[0].Kart.Ad.StartsWith("Donatı çeşitleri"), $"'{s}' hesap kartını açar → {m.Ara(s)[0].Kart.Anahtar}");
        void Ilk(string soru, params string[] bek) { var r = m.Ara(soru); var a = r.Count > 0 ? r[0].Kart.Anahtar : "-"; Onay(bek.Any(x => a.StartsWith(x)), $"'{soru}' → {string.Join(", ", r.Take(3).Select(x => $"{x.Kart.Anahtar} {x.Puan:0.00}"))}"); }
        Ilk("çizgiyi kalın yapmak", "LWEIGHT"); Ilk("kalın çizgi nasıl yapılır", "LWEIGHT", "Çizgi kalınlığını"); Ilk("çizgi çok kalın", "LWEIGHT", "Çizgi kalınlığını"); Ilk("nesne silinmiyor", "Nesneyi seçemiyorum"); Ilk("yazı silinmiyor", "Nesneyi seçemiyorum");
        Ilk("layer silinmiyor", "LAYDEL"); Ilk("viewport nasıl kilitlenir", "MVIEW"); Ilk("hacim nasıl ölçülür", "MEASUREGEOM"); Ilk("silindir çizmek istiyorum", "CYLINDER"); Ilk("kareli arka planı kaldırmak", "Izgara");
        Ilk("çizgiyi -1.50 aşağı kaydırmak", "MOVE"); Ilk("4Ø16 nasıl çizilir", "Kiriş kesiti", "DONUT"); Ilk("bütün kapıları başka kapıyla değiştirmek", "Bir bloğu başka"); Ilk("kalıp planı nedir", "Kalıp planı");
        Onay(m.Ara("4Ø16 ne demek")[0].Kart.Ad.StartsWith("4Ø16"), "anlam sorusu yine hesap kartını açar");
        Onay(m.Anla("\ud83d").sonuclar.Count == 0, "yarım emoji çökertmez");
        var mo = new Motor(b); mo.Ogren("line", "WIPEOUT"); Onay(mo.Ara("line")[0].Kart.Kod == "WIPEOUT", "öğrenilen kart komut adında da ilk sırada"); mo.Ogren("C30/37", "WIPEOUT"); Onay(mo.Ara("C30/37")[0].Kart.Kod == "WIPEOUT", "öğrenilen kart proje yazısında da ilk sırada");

        // ---------- Denetim
        long id = 0;
        Nesne L(double x1, double y1, double x2, double y2, string k = "AKS") => new() { Kimlik = ++id, Tur = "LINE", Katman = k, Noktalar = { (x1, y1), (x2, y2) }, MinX = Math.Min(x1, x2), MaxX = Math.Max(x1, x2), MinY = Math.Min(y1, y2), MaxY = Math.Max(y1, y2) };
        Nesne P(bool kapali, params (double, double)[] n) => new() { Kimlik = ++id, Tur = "LWPOLYLINE", Katman = "KOLON", Kapali = kapali, Noktalar = n.ToList(), MaxX = 1, MaxY = 1 };
        int Say(string s, params Nesne[] n) => Denetim.Yap(new CizimVerisi { Nesneler = n.ToList(), Birim = 5 }).bulgular.FirstOrDefault(x => x.Baslik.Contains(s)) is { } x ? Math.Max(1, x.Yerler.Count) : 0;
        Nesne[] doseme = { L(0, 0, 500, 0), L(500, 0, 500, 400), L(500, 400, 0, 400), L(0, 400, 0, 0), L(3, 100, 497, 100), L(3, 200, 497, 200), L(3, 300, 497, 300) };
        Onay(Say("birleşmiyor", doseme) == 0, "paspayı boşluğu hata değil");
        Onay(Say("birleşmiyor", L(0, 0, 400, 0), L(400, 0, 400, 300), L(400, 300, 0, 300), L(0, 299, 0, 0)) == 1, "3 m çizgilerde 1 cm boşluk bulunur");
        Onay(Say("tam üstünde", L(0, 0, 400, 0), L(-1e-14, -1e-14, 400, -1e-14)) == 1, "-0 ile yazılmış kopya bulunur");
        Onay(Say("tam üstünde", L(0, 0, 400, 0), L(0, 0, 400, 0, "DUVAR")) == 0, "farklı katmandaki çakışma hata değil");
        Onay(Say("tam üstünde", P(true, (0, 0), (30, 0), (30, 60), (0, 60)), P(true, (30, 60), (30, 0), (0, 0), (0, 60))) == 1, "ters yönlü, başka köşeden başlayan aynı dikdörtgen kopyadır");
        Onay(Say("tam üstünde", P(true, (0, 0), (30, 0), (30, 60), (0, 60)), P(true, (0, 0), (30, 60), (30, 0), (0, 60))) == 0, "köşeleri aynı kum saati kopya değildir");
        var yay = P(false, (0, 0), (10, 0)); yay.Yaylar.AddRange(new[] { 1.0, 0 }); var tersYay = P(false, (10, 0), (0, 0)); tersYay.Yaylar.AddRange(new[] { -1.0, 0 }); var karsi = P(false, (0, 0), (10, 0)); karsi.Yaylar.AddRange(new[] { -1.0, 0 });
        Onay(Say("tam üstünde", yay, tersYay) == 1, "ters çizilmiş aynı yay kopyadır"); Onay(Say("tam üstünde", yay, karsi) == 0, "karşı yay kopya değildir");
        Nesne Blok(double x, double a) => new() { Kimlik = ++id, Tur = "INSERT", Katman = "KOLON", Imza = "S|" + a, Noktalar = { (x, 0) } };
        Onay(Say("tam üstünde", Blok(0, 0), Blok(0, 0)) == 1, "üst üste blok bulunur"); Onay(Say("tam üstünde", Blok(0, 0), Blok(0, 90), Blok(5, 0)) == 0, "döndürülmüş ya da kaymış blok kopya değil");
        var kat1 = L(0, 0, 400, 0); var kat2 = L(0, 0, 400, 0); kat2.Z = 300; Onay(Say("tam üstünde", kat1, kat2) == 0, "üst kattaki kiriş kopya değil");
        var z1 = L(0, 50, 400, 50); z1.Yuksekte = true; Onay(Say("yükseklikte", L(0, 0, 400, 0), L(0, 10, 400, 10), z1) == 1, "Z farkı bulunur");
        Onay(Say("yükseklikte", L(0, 0, 400, 0), L(0, 10, 400, 10), z1, new Nesne { Kimlik = 999, Tur = "3DSOLID" }) == 0, "3B çizimde Z uyarısı yok");
        Onay(b.KomutBul("FLATTEN") != null, "FLATTEN kartı var");

        // ---------- İstem çevirisi
        { var g = b.Istemler.Cevir("UNDO", "Enter the number of operations to undo or [Auto/Control/BEgin/End/Mark/Back] <1>:"); Onay(g != null && g.Metin.StartsWith("Kaç adım") && g.Secenekler.Count == 6 && g.Secenekler.All(x => x.Turkce.Length > 0) && g.Secenekler.Any(x => x.Yaz == "BE" && x.Turkce == "grubu başlat"), "UNDO istemi: " + g?.Metin + " " + string.Join(";", g?.Secenekler.Select(x => x.Yaz + "=" + x.Turkce) ?? [])); }
        string Sec(string k, string ms, string h) => b.Istemler.Cevir(k, ms)?.Secenekler.FirstOrDefault(x => x.Yaz == h)?.Turkce ?? "YOK";
        Onay(Sec("MVIEW", "Specify corner of viewport or [ON/OFF/Fit/Shadeplot]:", "F").Contains("kâğıdı"), "MVIEW Fit"); Onay(Sec("PEDIT", "Enter an option [Close/Join/Fit]:", "F") == "yumuşat", "PEDIT Fit"); Onay(Sec("REVCLOUD", "Specify first corner point or [Arc length/Object/Rectangular/Polygonal]:", "R") == "dikdörtgen", "REVCLOUD R");
        Onay(Sec("ARRAY", "Enter array type [Rectangular/PAth/POlar]:", "R") == "satır-sütun", "ARRAY R"); Onay(Sec("TRIM", "Select object to trim or [cuTting edges/Crossing/mOde]:", "O").Contains("hızlı"), "TRIM mOde"); Onay(Sec("COPY", "Specify base point or [Displacement/mOde]:", "O").Contains("çoklu"), "COPY mOde");

        // ---------- Dersler: sayılarla anlatılan ölçüler tutmalı
        Onay(b.Dersler.Count == 10, "ders sayısı " + b.Dersler.Count); Onay(Math.Abs(8 * Math.Sqrt(28 * 28 + 17 * 17) - 262.05) < 0.5, "merdiven çizgisi boyu"); Onay(30 + 470 + 30 == 530 && 5 + 10 * 10 == 105 && 105 + 20 + 11 * 20 + 20 == 470 - 105, "kiriş etriye aralıkları tutuyor");
        foreach (var d in b.Dersler) foreach (var a in d.Adimlar) Onay(a.Goster.Length == 0 || b.KomutBul(a.Goster) != null, $"{d.Ad}: gösterilecek komut {a.Goster}");

        // ---------- Kullanım ve günün kısayolu
        var u = new Kullanim(); var g1 = new DateTime(2026, 12, 26);
        Onay(u.BugununKisayolu(b, g1) == null, "kullanım yokken öneri yok");
        for (int i = 0; i < 9; i++) u.Say(b.KomutBul("TRIM")); for (int i = 0; i < 6; i++) u.Say(b.KomutBul("OFFSET")); for (int i = 0; i < 20; i++) u.Say(b.KomutBul("LAYISO")); u.Say(null);
        Onay(u.BugununKisayolu(b, g1)?.Kod == "TRIM", "en çok kullanılan, kısayolu olan komut önerilir"); for (int i = 0; i < 50; i++) u.Say(b.KomutBul("LINE")); Onay(u.BugununKisayolu(b, g1)?.Kod == "TRIM", "gün içinde değişmez");
        Onay(u.BugununKisayolu(b, g1.AddDays(1))?.Kod == "LINE", "ertesi gün başka öneri"); u.Bilinen.Add("LINE"); Onay(u.BugununKisayolu(b, g1.AddDays(1)) == null, "biliyorum deyince kalkar"); Onay(u.BugununKisayolu(b, g1.AddDays(2))?.Kod is "TRIM", "bilinen bir daha gelmez");

        // ---------- Ayarlar (geçici klasörde)
        var eski = Ayarlar.Klasor; Ayarlar.Klasor = Path.Combine(Path.GetTempPath(), "asistan-sinama-" + Environment.ProcessId);
        try
        {
            var a = new Ayarlar(); a.AdimIsaretle("Ders", 0, true); var a2 = Ayarlar.Yukle(); a2.AdimIsaretle("Ders", 1, true); a.AdimIsaretle("Ders", 2, true);
            Onay(Ayarlar.Yukle().Biten("Ders").SetEquals(new[] { 0, 1, 2 }), "iki pencere birbirinin ders ilerlemesini silmez");
            var p1 = Ayarlar.Yukle(); var p2 = Ayarlar.Yukle(); p1.Kullanim.Sayac["TRIM"] = 7; p2.Degistir(() => { p2.AcilistaAc = false; p2.Kullanim.Bilinen.Add("LINE"); }); p1.KullanimiKaydet(hemen: true);
            Onay(Ayarlar.Yukle() is { AcilistaAc: false } p3 && p3.Kullanim.Bilinen.Contains("LINE") && p3.Kullanim.Sayac["TRIM"] == 7, "iki pencere birbirinin ayarını geri almaz");
            var e2 = Ayarlar.Cozumle("{\"Dersler\":{\"Basit oda planı\":[0,1,2,3,4,5,6,7,8,9,10],\"Paftaya yerleştir ve PDF al\":[0,5]}}"); Onay(e2.Biten("Basit oda planı").Count == 12 && e2.Biten("Paftaya yerleştir ve PDF al").SetEquals(new[] { 0, 6 }), "1.2'nin ders ilerlemesi yeni adımlara taşınır");
            foreach (var (ders, adim) in new[] { ("Basit oda planı", 12), ("Statik 1: Kalıp planı", 20), ("Paftaya yerleştir ve PDF al", 7) }) Onay(b.Dersler.Single(x => x.Ad == ders).Adimlar.Count == adim, ders + " adım sayısı");
            var dosya = Path.Combine(Ayarlar.Klasor, "ayarlar.json"); File.WriteAllText(dosya, "{ \"Dersler\": { \"Ders\": [0,"); Ayarlar.Yukle(); Onay(File.Exists(Path.Combine(Ayarlar.Klasor, "ayarlar-bozuk.json")), "bozuk ayar yedeklenir");
            var n = Ayarlar.Cozumle("{\"Dersler\":null,\"Ogrenilen\":null,\"Kullanim\":{\"Sayac\":null}}"); Onay(n.Dersler != null && n.Ogrenilen != null && n.Kullanim.Sayac != null, "null alanlar dolar"); Onay(Ayarlar.Cozumle("{\"TurkceIpucu\":false,\"Dersler\":{}}") is { TurkceIpucu: false, KisayolOner: true }, "eski sürümün ayarı okunur");
        }
        finally { if (Directory.Exists(Ayarlar.Klasor)) Directory.Delete(Ayarlar.Klasor, true); Ayarlar.Klasor = eski; }

        // ---------- Yerel yapay zekâ (sahte sunucuyla)
        using var sunucu = new HttpListener(); int kapi = 0;
        for (int i = 0; i < 20 && kapi == 0; i++) try { var k = Random.Shared.Next(20000, 60000); sunucu.Prefixes.Clear(); sunucu.Prefixes.Add($"http://127.0.0.1:{k}/"); sunucu.Start(); kapi = k; } catch (HttpListenerException) { }
        string mod = "iyi", gelen = "";
        _ = Task.Run(async () =>
        {
            while (sunucu.IsListening)
            {
                HttpListenerContext c; try { c = await sunucu.GetContextAsync(); } catch { return; }
                try
                {
                    async Task Yaz(string s) { var v = Encoding.UTF8.GetBytes(s + "\n"); await c.Response.OutputStream.WriteAsync(v); await c.Response.OutputStream.FlushAsync(); }
                    if (c.Request.Url!.AbsolutePath == "/api/tags") await Yaz("""{"models":[{"name":"nomic-embed-text:latest"},{"name":"dev:cloud"},{"name":"qwen:9b"}]}""");
                    else
                    {
                        gelen = await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                        if (mod == "yok") { c.Response.StatusCode = 404; await Yaz("""{"error":"model 'x' not found"}"""); }
                        else if (mod == "bozuk") await Yaz("<html>");
                        else if (mod == "asili") { await Yaz("""{"message":{"content":"1. TRIM"},"done":false}"""); await Task.Delay(4000); }
                        else { await Yaz("""{"message":{"content":"1. **TRIM** yaz.\n"},"done":false}"""); await Yaz("""{"message":{"content":"2. SUPERKES komutuyla `ENTER` bas."},"done":false}"""); await Yaz("""{"message":{"content":""},"done":true}"""); }
                    }
                    c.Response.Close();
                }
                catch { }
            }
        });
        var z = new YerelZeka(b, $"http://127.0.0.1:{kapi}/"); var ms = await z.Modeller(); Onay(ms.SequenceEqual(new[] { "qwen:9b" }), "bulut ve gömme modelleri elenir: " + string.Join(",", ms));
        var y = await z.Sor("çizgiyi kes", m.Ara("çizgiyi kes").Select(x => x.Kart).ToList(), "qwen:9b"); Onay(y.Metin == "1. TRIM yaz.\n2. SUPERKES komutuyla ENTER bas.", "yanıt temizlenir: " + y.Metin); Onay(y.Kartlar.Single().Kod == "TRIM" && y.Supheli.SequenceEqual(new[] { "SUPERKES" }), "uydurma komut işaretlenir: " + string.Join(",", y.Supheli)); Onay(gelen.Contains("\"think\":false") && gelen.Contains("KARTLAR"), "istek içeriği");
        Onay(z.Denetle("MIRRTEXT değerini 0 yap, KAPIDEGIS yaz").supheli.SequenceEqual(new[] { "KAPIDEGIS" }), "kartlarda geçen değişken adı uydurma sayılmaz");
        { var q = z.Denetle("MERDİVEN kartına bak, KIRIŞ çiz, YAPIŞTIR"); Onay(q.supheli.Count == 0 && q.bilinen.Count == 0, "Türkçe büyük harfli kelime komut sayılmaz: " + string.Join(",", q.supheli)); Onay(z.Denetle("TRIM'i ve LINE. OFFSET, KAPIDEGIS").bilinen.Count == 3, "ekli adlar bulunur"); }
        async Task<string> HataAl(YerelZeka q, CancellationToken t = default) { try { await q.Sor("a", new List<Kart>(), "x", null, t); return ""; } catch (ZekaHatasi e) { return e.Message; } catch (OperationCanceledException) { return "iptal"; } }
        mod = "yok"; Onay((await HataAl(z)).Contains("not found"), "model yok hatası"); mod = "bozuk"; Onay((await HataAl(z)).Contains("beklenmedik"), "bozuk yanıt hatası");
        mod = "asili"; using (var i = new CancellationTokenSource(400)) { var sw = System.Diagnostics.Stopwatch.StartNew(); Onay(await HataAl(z, i.Token) == "iptal" && sw.ElapsedMilliseconds < 2500, "durdurma çalışır"); }
        sunucu.Stop(); try { await z.Modeller(); Onay(false, "kapalı sunucu"); } catch (ZekaHatasi e) { Onay(e.Message.Contains("Ollama çalışmıyor"), "kapalı sunucu iletisi"); }
        try { _ = new YerelZeka(b, "http://example.com/"); Onay(false, "uzak adres"); } catch (ArgumentException) { ok++; }
        Onay(b.Kartlar.Where(k => k.Tur == Tur.Komut).Chunk(5).All(k => z.Yonerge(k).Length <= 7500), "yönerge sınırı");
        Console.WriteLine($"{ok} yeni denetim geçti, {hata} hata");
        if (hata > 0) Environment.ExitCode = 1;
    }
}
