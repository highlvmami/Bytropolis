# Değişiklikler

Biçim [Keep a Changelog](https://keepachangelog.com/tr/1.1.0/), sürümler [SemVer](https://semver.org/lang/tr/) kurallarına uyar.

## [Yayımlanmadı]

## [0.1.1] - 2026-12-25

### Eklendi
- Şehir artık bir adada: tepeler, ormanlar, deniz, yelkenliler, bulutlar, kuşlar, balonlar, rüzgâr gülleri, deniz feneri ve çevre yolu; beş temanın her birinin kendi arazisi var
- Kaldırımlarda ağaçlar ve gece yanan sokak lambaları
- Bunların hepsi Ayarlar > Şehir'den kapatılabilir
- Boş alanlarda fıskiyeli parklar, yaya geçitleri, büyük mahallelerin çevresinde dolaşan havai tramvay
- Liman ve havaalanı: canlı izleme açıkken İndirilenler'e büyük dosya gelince gemi yanaşır, küçük dosya gelince uçak iner
- Mevsimler: ağaçlar ilkbaharda çiçek açar, sonbaharda sararır; yılbaşında ve bayram gecelerinde havai fişek, aralık sonunda ışıklar
- Üç yeni tema: çöl, uzay üssü, orta çağ
- Araba sürme (C): sokaklarda ve adada
- Benzer fotoğraflar: art arda çekilmiş, küçültülmüş ya da hafif düzenlenmiş olanlar yan yana gelir, kalacak olanı sen seçersin
- Kullanılmayan programlar listesi; kaldırma Windows'un kendi ayar sayfasında yapılır
- Belediye raporunu PDF ve Excel olarak kaydetme
- Temizlik sihirbazı: geçici dosyalar, yeniden üretilebilenler, kopyalar, eski kurulumlar, boş klasörler ve uzun süredir açılmayan büyük dosyalar; "10 GB yer aç" en az riskliden başlayarak önerir, seçilenler yalnız sepete girer
- Boş alan sınırın altına inince uyarı ve haftalık özet
- Fotoğraf, video ve metin önizlemesi; sağ tık menüsü
- Oyun koluyla gezinme, drone turu (T) ve turun videosunu kaydetme

### Değişti
- Kamera iki kat daha uzağa çekilebilir; uzaktan bakınca sis şehri örtmez
- Sokakta yürürken fare tekerleğiyle ya da − ile uzaklaşmak yürüyüşten çıkarır
- Kopya aramak ve önizlemek dosyaların son erişim zamanını değiştirmez
- Bellek kullanımı azaldı: 665 bin dosyalı bir diskte 0.1.0'da 712 MB iken taramadan hemen sonra ortalama 585 MB; pencere küçükken tarayıcı da önbelleğini bırakır
- Pencere 30 saniye tepside ya da 10 dakika küçültülmüş kalınca 3B kısım kapanır, bellek kullanımı yaklaşık dörtte birine iner; açınca aynı şehir gelir
- Bina seçiliyken ya da arabalar gezerken ekran kartı yarı yarıya daha az çalışır

### Düzeltildi
- Masaüstü ya da Başlat kısayolu istemeden kurmak, başka klasördeki bir Bytropolis kopyasının kısayolunu, sağ tık menüsünü ve açılışta başlama ayarını silmez

## [0.1.0] - 2026-12-25

### Eklendi
- Uygulama iskeleti: WPF penceresi, WebView2 içinde Three.js sahnesi, sürümlü mesajlaşma, TR ve EN arayüz, açık ve koyu tema
- Tarama: sürücü veya klasör seçme, canlı ilerleme, duraklatma ve iptal, hariç tutulanlar, erişilemeyen yerlerin sayısı
- Son tarama önbellekten açılır, arkada yenilenir
- 3D şehir: klasör mahalle, dosya bina; dosya türüne göre bina, küçük dosyalar apartmanı, mini harita, yol çubuğu
- Renk modları (tür, yaş, boyut, silinebilirlik) ve renk körlüğüne uygun palet
- 2D plan görünümü ve listeler: en büyük dosyalar, klasörler, türler, geçici ve terk edilmiş olanlar
- Gezinme: fare ve klavye, sokakta yürüyüş, anında arama, birleşen filtreler, bina ve mahalle kartı, yer imleri (1–9 tuşları), karta geçmek için F6, sepete koymak için Delete
- Terk edilmiş binalar, geliştirici çıktıları ve bilinen önbellekler işaretlenir, her birinin ne olduğu yazar
- Kurulum sihirbazı: dil, lisans, konum, bileşenler, ilerleme ve geri alma; yönetici izni istemez
- Güncelleme: arka planda kontrol ve indirme, sürüm atlama, beta kanalı, Yenilikler kartı
- Açılamayan sürümden kendiliğinden geri dönüş; ayarlar ve geçmiş yedekten gelir
- Yasak bölgeler: Windows, programlar, sürücü ve profil kökleri, önyükleme dosyaları ve kendi eklediklerin korunur
- Temizlik sepeti, silmeden önce onay penceresi, Geri Dönüşüm Kutusu'na gönderme, geri alma ve işlem geçmişi
- Başka sürücüye doğrulayarak taşıma
- İkiz kuleler: içeriği bayt bayt aynı dosyalar bulunur, hangisinin kalacağını sen seçersin, son kopya silinemez
- Canlı şehir: dosya oluşunca inşaat, büyüyünce yeni kat, silinince yıkım, taşınınca uçarak yeni mahalleye gitme; yoğun değişiklikte özet
- İzleme olay kaçırırsa bunu söyler ve yeniden tarar; canlı izleme ayardan kapatılabilir
- Gece-gündüz, hava durumu, trafik ve disk doldukça kirlenen hava
- Zaman makinesi: her taramadan sonra küçük bir kayıt, geçmişteki şehre dönme, hızlandırılmış oynatma, "son bir ayda ne büyüdü" görünümü
- Disk doluluk grafiği ve yeterli geçmiş varsa dolma tahmini; geçmişin boyut sınırı ayarlanabilir, geçmiş silinebilir
- Belediye raporu, süresi ve cezası olmayan rozetler, beş şehir teması
- Fotoğraf modu ve şehir kartı; kartta dosya adları sen açmadıkça görünmez
- İsteğe bağlı tepsi simgesi, ayarları dışa ve içe aktarma, Hakkında sekmesi

### Düzeltildi
- `C:` yazılarak açılan sürücünün yerine o an içinde bulunulan klasör taranıyordu
- Windows'un sıkıştırdığı dosyalar (ör. Edge) diskte 0 bayt görünüyordu
- Aynı dosyaya giden hard link'lerde alanı taşıyan yol taramadan taramaya değişebiliyordu
