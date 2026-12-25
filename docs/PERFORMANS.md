# Performans

Ölçümler gerçek çalıştırmalardır. Test bilgisayarı: Intel Core i5-1235U, Intel UHD (tümleşik), 8 GB bellek, NVMe SSD, Windows 11 (26300), 1344×821 pencere. Ölçüm sırasında başka uygulamalar da açıktı.

| Ölçüt | Hedef | Ölçülen | Durum |
|---|---|---|---|
| Açılış, önbellek varken şehir görünene kadar | 3 sn altı | 4,7–5,5 sn (ilk soğuk açılış 10,8 sn) | Ulaşılamadı |
| 500 bin dosyalık SSD taraması | 60 sn altı | 659 bin dosya, 149 bin klasör: 14–22 sn | Tamam |
| Tümleşik ekran kartında Orta kalite | 30+ FPS | Dönerken 41–48 FPS (1 milyon düğüm, 31 bin bina) | Tamam |
| Harici ekran kartında Yüksek kalite | 60 FPS | Test edilmedi, harici kart yok | – |
| Arayüzün tek seferde donması | 100 ms | Pencere donmuyor; sahne ilk şehirde 451 ms, arka plan yenilemesinde 139 ms | Kısmen |
| 500 bin dosyada bellek, WebView2 dahil | 1 GB altı | 573 MB özel, 866 MB çalışma kümesi (659 bin dosya) | Tamam |
| Küçültülmüşken işlemci | %1 civarı | Açık ama hareketsizken %0,96 | Küçültülmüş hali ayrıca ölçülecek |

## Neden ulaşılamadı

- **Açılış:** Sürenin 2,5–3 saniyesi WebView2'nin tarayıcı süreçlerini başlatmasıdır. Şehir bu sırada diskten okunup planlanır, sahne hazır olunca 60–80 ms içinde gönderilir; geriye ilk çizim kalır.
- **Sahnenin donması:** 40 bin bina tek karede ekran kartına yüklenir. Yükleme sırasında WPF penceresi çalışır, düğmeler tepki verir.

## Ne yapıldı

- Binalar tek `InstancedMesh`'tir, bütün şehir 10–25 çizim çağrısıdır.
- Tablalar üstten alta çizilir; altta kalan yüzeyler boyanmadan elenir.
- Gölge haritası kamera dururken yenilenir, dönerken eskisi kullanılır.
- Adlar pakette ham durur, yalnız gösterilince çözülür.
- Hareket yokken çizim yapılmaz.

## Yeniden ölçmek

```
Bytropolis.App.exe --large 1000000
dotnet run -c Release tools/olcum.cs -- sahte 1000000
dotnet run -c Release tools/olcum.cs -- tara "<klasör>"
```
