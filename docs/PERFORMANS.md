# Performans

Ölçümler gerçek çalıştırmalardır. Test bilgisayarı: Intel Core i5-1235U, Intel UHD (tümleşik), 8 GB bellek, NVMe SSD, Windows 11 (26300), 1344×821 pencere. Ölçüm sırasında başka uygulamalar da açıktı.

| Ölçüt | Hedef | Ölçülen | Durum |
|---|---|---|---|
| Açılış, önbellek varken şehir görünene kadar | 3 sn altı | 4,8–5,8 sn (ilk soğuk açılış 10,6 sn) | Ulaşılamadı |
| 500 bin dosyalık SSD taraması | 60 sn altı | 665 bin dosya, 150 bin klasör: 14–31 sn (en yavaşı, arkada başka bir deneme çalışırken) | Tamam |
| Tümleşik ekran kartında Orta kalite | 30+ FPS | Dönerken 41–48 FPS (1 milyon düğüm, 31 bin bina) | Tamam |
| Harici ekran kartında Yüksek kalite | 60 FPS | Test edilmedi, harici kart yok | – |
| Arayüzün tek seferde donması | 100 ms | Pencere donmuyor; sahne ilk şehirde 451 ms, arka plan yenilemesinde 139 ms | Kısmen |
| 500 bin dosyada bellek, WebView2 dahil | 1 GB altı | 594 MB özel, 493 MB çalışma kümesi (665 bin dosya, canlı izleme açık, Orta kalite) | Tamam |
| Küçültülmüşken işlemci | %1 civarı | %0,8–1,2 (C: canlı izlenirken) | Tamam |

## Neden ulaşılamadı

- **Açılış:** Pencere 1,5. saniyede açılır, WebView2'nin tarayıcı süreçleri 1,5–2,5 saniye daha ister. Süreçler görünmez bir pencereyle önceden başlatılarak da denendi; toplam süre kısalmadı, işlemci iki işi aynı anda yapamadı. Kazandırmayan kod eklenmedi. Şehir bu sırada diskten okunup planlanır, sahne hazır olunca 60–80 ms içinde gönderilir; geriye ilk çizim kalır.
- **Sahnenin donması:** 40 bin bina tek karede ekran kartına yüklenir. Yükleme sırasında WPF penceresi çalışır, düğmeler tepki verir.

## Şehrin çevresi

Ada, deniz ve sokak süsleri açıkken bir kare, 40 bin binalı C: şehrinde ortanca 14,7 yerine 17 ms sürer (Orta kalite, Intel UHD). Arazi şehirden sonra çizilir, binaların arkasında kalan yeri boyanmaz. Yalnız çevre kımıldıyorsa sahne saniyede 15 kare çizer; pencere arkadayken ve pilde bu da durur. Pencere öndeyken işlemci %1,1'den %2,8'e çıkar.

## Yoğun değişiklik

30.000 dosya üç dakika boyunca art arda oluşturuldu (`npm install` benzeri). Sahnenin en uzun takılması 0,4 saniye oldu, sonunda bütün dosyalar sayılmıştı. Bir günün anlık görüntüsü 662 bin dosyalık diskte 196 KB tutar ve 96 ms sürer.

## Bellek nereye gidiyor

665 bin dosyalık C:, Orta kalite, yayın derlemesi; süreçlerin özel belleği, tarama bittikten 15 saniye sonra, birer ölçüm:

| Parça | 0.1.0 | Şimdi |
|---|---|---|
| Çekirdek (dosya ağacı, pencere) | 310 MB | 234 MB |
| Sahne (JavaScript) | 118 MB | 84 MB |
| Ekran kartı süreci | 231 MB | 223 MB |
| WebView2'nin kalanı | 50 MB | 50 MB |
| Toplam | 712 MB | 594 MB |

Aynı adlı dosyalar tek dizgeyi paylaşır, dizilerin boş kuyruğu tarama bitince bırakılır ve sahnenin geçici belleği hemen toplatılır. Ekran kartı payını kalite belirler: örnek şehirde Düşük 153, Orta 196, Yüksek 335 MB. Yüksek kalitenin farkı büyük gölge haritası ve daha çok pikseldir.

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
