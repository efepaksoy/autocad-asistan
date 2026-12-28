# AutoCAD Asistan

AutoCAD 2027'nin içinde açılan Türkçe rehber paneli. Ne yapmak istediğini kendi cümlenle yazarsın, panel uygun komutu ve adımlarını gösterir.

## Özellikler

- Yazım hatalarını anlayan, internetsiz çalışan Türkçe soru arama
- Komut satırındaki soruların ve seçeneklerin Türkçe karşılığı
- Çizim denetimi: birleşmeyen köşeler, üst üste binen nesneler, elle yazılmış ölçüler
- Donatı ve eleman yazılarını açıklama (8Ø16, Ø8/20/10, S101 30/60)
- Çizilen nesnenin ölçüsünü kontrol eden uygulamalı dersler
- İsteğe bağlı yerel yapay zekâ (Ollama)

## Kurulum

1. AutoCAD'i kapat.
2. `KUR.bat` dosyasına çift tıkla.
3. AutoCAD'i aç. Panel sağda açılır; açılmazsa komut satırına `ASISTAN` yaz.

Ayrıntılar `OKU BENI.txt` dosyasındadır. Kaldırmak için `KALDIR.bat` dosyasını çalıştır.

## Geliştirme

Kaynak kod `kaynak kod` klasöründedir. .NET 10 SDK ve kurulu AutoCAD 2027 gerekir; adımlar `kaynak kod/NASIL DERLENIR.txt` dosyasındadır.

## Üçüncü taraf veri

`kaynak kod/AutocadAsistan/Bilgi/gunluk-kelimeler.txt` kelime listesi [wordfreq](https://github.com/rspeer/wordfreq) (Robyn Speer) verisinden türetilmiştir; veri lisansı [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).

## Not

Statik bilgiler geneldir; yönetmelik ve projenin kendi notları esastır. Çizim denetimi, projenin taşıyıcı olarak doğru olduğunu göstermez.