<p align="center"><img src="assets/logo.png" width="112" alt="Bytropolis logosu: sekiz bloktan oluşan şehir silueti" /></p>
<h1 align="center">Bytropolis</h1>
<p align="center">Diskin, yaşayan bir 3D şehir olarak. Klasörler mahalle, dosyalar bina.</p>
<p align="center"><a href="README.md">English</a></p>

> [!NOTE]
> Bytropolis geliştiriliyor ve henüz yayımlanmış bir sürümü yok. Bu sayfa yalnız kaynaktan çalıştırınca gerçekten olanları yazar. Gerisi [yol haritasında](#yol-haritası).

## Bugün çalışanlar

- Bir sürücüyü ya da klasörü yönetici izni istemeden tarar, şehri tarama sürerken kurar
- Taban alanı dosyanın diskte kapladığı yeri gösterir, her dosya türünün kendi bina biçimi vardır
- Türe, yaşa, boyuta veya silinebilirliğe göre renk, renk körlüğüne uygun palet
- 2D plan görünümü, mini harita, en büyük dosya ve klasör listeleri, arama ve filtreler
- Türkçe ve İngilizce, açık ve koyu tema

## Kaynak koddan derleme

Windows 10 22H2 veya üstü, [.NET 10 SDK](https://dotnet.microsoft.com/download) ve [Node.js 24](https://nodejs.org) gerekir.

```powershell
git clone https://github.com/highlvmami/Bytropolis
cd Bytropolis
dotnet build
dotnet run --project src/Bytropolis.App -- --demo
```

`--demo` diskine bakmadan örnek bir şehir açar.

Testler:

```powershell
dotnet run --project tests/Bytropolis.Tests
npm test --prefix src/city-web
```

## Gizlilik

Dosya adları, yollar ve disk verisi bilgisayarından çıkmaz. Telemetri, hesap ve uzaktan hata raporu yoktur. Log dosyalarında yollar maskelenir.

## Tasarım belgeleri

[Mimari](docs/MIMARI.md), [kararlar](docs/KARARLAR.md) ve [özellik takibi](docs/OZELLIKLER.md).

## Yol haritası

1. Kurulum sihirbazı ve otomatik güncelleme
2. Güvenli temizlik: her şey Geri Dönüşüm Kutusu'na gider, sistem klasörleri kapalıdır
3. Kopya bulucu
4. Canlı şehir: dosyalar değiştikçe inşaat, yıkım ve trafik
5. Zaman makinesi: geçen aydan beri ne büyüdü

## Katkı

Hata kaydı ve pull request'ler açık. Testler geçmeli, commit'ler [Conventional Commits](https://www.conventionalcommits.org) biçiminde olmalı.

## Lisans

[MIT](LICENSE). Üçüncü taraf bileşenler [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) dosyasında.

Fikri beğendiysen bir yıldız, başkalarının da bulmasına yardım eder.
