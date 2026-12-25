<p align="center"><img src="assets/logo.png" width="112" alt="Bytropolis logosu: sekiz bloktan oluşan şehir silueti" /></p>
<h1 align="center">Bytropolis</h1>
<p align="center">Diskin, yaşayan bir 3D şehir olarak. Klasörler mahalle, dosyalar bina.</p>
<p align="center"><a href="README.md">English</a></p>

<p align="center"><img src="assets/tanitim/city.gif" width="720" alt="Örnek şehir dönerken gündüzden geceye geçiyor" /></p>

> [!NOTE]
> Bu erken bir sürümdür. Neyin henüz denenmediği [elle test listesinde](docs/ELLE-TEST.md) yazar. Buradaki bütün görseller uygulamanın içindeki örnek şehirdendir, gerçek bir disk değildir.

## Özellikler

**Yerin nereye gittiğini gör**
- Bir sürücüyü ya da klasörü yönetici izni istemeden tarar. Şehir, tarama sürerken yükselir
- Taban alanı dosyanın diskte kapladığı yerdir, her dosya türünün kendi bina biçimi vardır
- Türe, yaşa, boyuta veya silinebilirliğe göre renk, renk körlüğüne uygun palet
- Arama, filtreler, en büyük dosya ve klasör listeleri, yer imleri, mini harita, 2D plan ve sokakta yürüyüş

**Korkmadan temizle**
- Binaları sepete koy, gözden geçir, Geri Dönüşüm Kutusu'na gönder. Bytropolis kalıcı silme yapamaz
- Windows, program klasörleri, sürücü kökleri ve senin eklediğin yerler yasak bölgedir
- Geri alma ve bütün işlemlerin geçmişi
- Temizlik sihirbazı: ne kadar yer gerektiğini söyle, en az riskliden başlayarak önersin
- Benzer fotoğraflar, boş klasörler ve aylardır açılmayan programlar
- Ada veya tarihe değil dosyanın tüm içeriğine (SHA-256) bakan ve her zaman en az bir kopyayı bırakan kopya bulucu

**Yaşayan bir şehir**
- Yeni dosya inşaatla yükselir, silinen yıkılır, taşınan yeni mahallesine uçar
- Zaman makinesi: diskin nasıl değiştiğini oynat, neyin büyüdüğünü gör, ne zaman dolacağını tahmin et
- Gece ve gündüz, diskin doluluğuna göre hava, sekiz şehir teması, mevsimleri olan bir ada, fotoğraf modu ve paylaşılabilir şehir kartı
- Sokaklarda araba sür ya da drone şehri gezdirsin, turu video olarak kaydet

**Sana uyar**
- Fotoğraf, video ve metin önizlemesi, sağ tık menüsü ve oyun kolu desteği
- Disk dolmadan uyarı, haftalık özet, PDF ya da Excel olarak rapor
- Klavyeyle tam kullanım, ekran okuyucu adları, azaltılmış hareket, %100–%200 ölçek
- Türkçe ve İngilizce, açık ve koyu tema

| | |
|---|---|
| ![Seçili bina ve kartı](assets/tanitim/city-tr.png) | ![Büyüme görünümü: büyüyenler kırmızı, gerisi gri](assets/tanitim/growth-tr.png) |
| ![Şehir gece](assets/tanitim/night-tr.png) | ![Orta çağ teması](assets/tanitim/theme-tr.png) |

## İndirme

`Bytropolis-Setup.exe` dosyasını [Releases](https://github.com/highlvmami/Bytropolis/releases) sayfasından al. Yalnız geçerli kullanıcıya kurulur, yönetici izni istemez. 64 bit Windows 10 22H2 veya üstü gerekir. WebView2 yoksa sihirbaz onu Microsoft'tan indirir.

### "Windows kişisel bilgisayarınızı korudu"

Kurulum dosyası kod imzalı değil, çünkü sertifika her yıl para ister. Bu yüzden Windows SmartScreen yayıncının bilinmediğini söyleyebilir. Bu uyarı Windows'un dosyayı tanımadığı anlamına gelir. Dosyanın zararlı olduğunu söylemez, güvenli olduğunu da söylemez.

Devam etmeden önce dosyayı bu deponun Releases sayfasından aldığına ve SHA-256 değerinin orada yazanla aynı olduğuna bak:

```powershell
Get-FileHash .\Bytropolis-Setup.exe -Algorithm SHA256
```

Aynıysa ve devam etmek istiyorsan **Ek bilgi**, sonra **Yine de çalıştır** seç. Farklıysa dosyayı sil. İstersen kendin de derleyebilirsin.

## Kaynak koddan derleme

Windows 10 22H2 veya üstü, [.NET 10 SDK](https://dotnet.microsoft.com/download) ve [Node.js 24](https://nodejs.org) gerekir.

```powershell
git clone https://github.com/highlvmami/Bytropolis
cd Bytropolis
dotnet build
dotnet run --project src/Bytropolis.App -- --demo
```

`--demo` diskine bakmadan örnek bir şehir açar. Kendi diskini taramak için yazma.

Testler:

```powershell
dotnet run --project tests/Bytropolis.Tests
npm test --prefix src/city-web
```

Kurulum dosyasını `tools/paketle.ps1` üretir.

## Gizlilik

Dosya adları, yollar ve disk verisi bilgisayarından çıkmaz. Telemetri, hesap ve uzaktan hata raporu yoktur. Uygulama internete yalnız güncelleme bakmak ve indirmek için, sihirbaz yalnız WebView2'yi ya da kendi yeni sürümünü almak için çıkar. Log dosyalarında yollar maskelenir.

## Güvenlik modeli

Silmeye tek yerde, C# çekirdeğinde karar verilir. 3D görünüm yalnız "şu bina" diyebilir; yol gönderemez, dosyaya dokunamaz. Bir şey taşınmadan önce çekirdek dosyayı açar, bağlantıların ve kısa adların ardındaki gerçek yerini bulur, yasak bölgelerle karşılaştırır ve hâlâ gördüğün dosya olduğunu doğrular. Emin olamazsa reddeder. Ayrıntılar ve bunun neye karşı korumadığı [güvenlik modelinde](docs/GUVENLIK-MODELI.md).

## Mimari

WPF penceresi, WebView2 içinde bir Three.js sahnesi barındırır. Tarama, koruma, dosya işlemleri ve geçmiş ayrı C# projeleridir. Bir güncelleme iki kez açılamazsa önceki sürüm kendiliğinden geri gelir.

[Mimari](docs/MIMARI.md), [kararlar](docs/KARARLAR.md), [performans](docs/PERFORMANS.md), [özellik takibi](docs/OZELLIKLER.md) ve [elle test listesi](docs/ELLE-TEST.md). Son ikisi neyin henüz denenmediğini açıkça yazar.

## Yol haritası

- 1.0: temiz bir Windows'ta kurulum ve GitHub'dan güncelleme denendikten sonra
- Proje sertifika masrafını karşılayabilirse kod imzası
- İsteğe bağlı hızlı NTFS taraması. [Fizibilite raporu](docs/HIZLI-TARAMA-T17.md) şu an yapmamayı öneriyor

## Katkı

Hata kaydı ve pull request'ler açık. Testler geçmeli, commit'ler [Conventional Commits](https://www.conventionalcommits.org) biçiminde olmalı.

## Lisans

[MIT](LICENSE). Üçüncü taraf bileşenler [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) dosyasında.

Fikri beğendiysen bir yıldız, başkalarının da bulmasına yardım eder.
