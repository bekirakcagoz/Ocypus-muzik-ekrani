# Müzik Ekranı

Ocypus işlemci soğutucusunun 3,5 inç USB ekranında o an çalan müziği ve YouTube videosunu gösteren küçük bir Windows programı.

*A small Windows tray app that shows the current song and YouTube video on the 3.5" USB LCD of an Ocypus CPU cooler. [English summary](#english) below.*

![Kapak ekranı](docs/ekran.png)

## Özellikler

- Spotify, Apple Music, Winamp ve tarayıcıda çalan YouTube için kapak, şarkı, sanatçı ve ilerleme çubuğu
- Sağ üstte çalan programın ikonu
- YouTube oynarken videonun kendisi tam ekran; duraklatınca kapak ekranı
- Hiçbir şey çalmıyorken saat ve tarih
- Hesap, şifre veya API anahtarı gerekmez

## Gereksinimler

- Windows 10 2004 (19041) veya üstü, 64 bit
- USB kimliği `33C3:7789` olan Ocypus ekranı. Yalnızca 640×480, 3,5 inç modelde (`TXW818-NV3052C-3.5inch-hor`, yazılım 2.9) denendi.

## Kurulum

1. [Son sürümden](https://github.com/bekirakcagoz/Ocypus-muzik-ekrani/releases/latest) `MuzikEkrani-Setup.exe` dosyasını indirip çalıştır. Yönetici izni gerekmez.
2. **Ocypus Display'i tepsi simgesinden kapat.** Ekranı aynı anda tek program kullanabilir.

Çıkmak için tepsideki simgeye sağ tıklayıp **Çıkış**'ı seç. Ocypus Display'i yeniden açınca eski temana dönersin.

## Bilinen sınırlar

- YouTube videosu için sekme önde olmalı, pencere simge durumuna küçültülmemeli. Pencerenin üstü tamamen kapanırsa kapak ekranına geçer.
- 16:9 videonun sağından ve solundan yaklaşık %12'şer kesilir, çünkü ekran 4:3'tür.
- Tarayıcılar Windows'a site adını bildirmez. Arka plandaki sekmeler YouTube sayılır.
- YouTube tarafı Firefox'ta denendi.

## Gizlilik

Program internete bağlanmaz ve hiçbir veri göndermez. Çalan medya bilgisini Windows'tan ve Winamp'tan, YouTube görüntüsünü açık tarayıcı penceresinden okur ve yalnızca USB ekrana yollar. Hata kaydı `%LOCALAPPDATA%\MuzikEkrani.log` dosyasındadır.

## Derleme

.NET 8 SDK ve kurulum dosyası için Inno Setup 6 gerekir.

```powershell
dotnet publish -c Release -o publish
publish\MuzikEkrani.exe --test test
ISCC.exe setup.iss
```

`--test`, kontrolleri çalıştırır, örnek kareleri `test` klasörüne yazar ve başarılıysa `ok.txt` oluşturur. Sonuna `live` eklenirse o an çalan medyanın karesini de üretir.

## Ekran protokolü

Ekran bir USB seri portudur (CDC). DTR ve RTS açık olmalıdır, yoksa yanıt vermez.

| Bayt | Anlamı |
|---|---|
| `55 AA` | Başlangıç |
| 2 bayt, küçük uçlu | Paketin toplam uzunluğu |
| 1 bayt | Komut: `6` cihaz bilgisi (JSON), `17` canlı görüntü |
| n bayt | Veri |
| 2 bayt, küçük uçlu | Önceki baytların toplamı |

Canlı görüntüde kareler paketlenmeden, düz JPEG olarak art arda yazılır (576×432, en fazla 75 KB). Komut `17` her 1,5 saniyede bir yinelenir. `FF D9 FF D9` görüntüyü bitirir.

## Lisans

[MIT](LICENSE). Bu bağımsız bir projedir; Ocypus, Spotify, Apple, YouTube veya Google ile bağlantısı yoktur. Adlar ve logolar sahiplerine aittir.

## English

Shows cover, title, artist and progress of whatever Spotify, Apple Music, Winamp or a YouTube tab is playing, with the source app's icon, on the Ocypus 3.5" LCD (USB `33C3:7789`). While a YouTube video plays in a visible tab, the video itself fills the panel. It needs no account or API key and makes no network connections. Close the vendor's Ocypus Display app first, because only one program can use the panel. The interface is in Turkish. Tested on one 640×480 panel (firmware 2.9) with Firefox. Not affiliated with Ocypus, Spotify, Apple or Google.
