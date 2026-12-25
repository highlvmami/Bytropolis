# Özellik takibi

Durumlar: **Bekliyor**, **Yapılıyor** (kod var, bitti ölçütlerinden en az biri eksik), **Bitti** (çalıştırılıp görüldü), **Test edildi** (ayrıca otomatik testi var ve geçiyor).

| Kod | Özellik | Aşama | Durum | Test | Not |
|---|---|---|---|---|---|
| T1 | Sürücü seçme | 2 | Yapılıyor |  | C: denendi; USB ve harici disk denenmedi |
| T2 | Tek klasör tarama ve klasörü pencereye sürükleyip bırakma | 2 | Yapılıyor | ScanTests | Sürükleyip bırakma denenmedi |
| T3 | Yönetici izni istemeden çalışan standart tarama | 2 | Bitti |  |  |
| T4 | Çok iş parçacıklı tarama | 2 | Yapılıyor |  | SSD denendi, HDD denenmedi |
| T5 | Canlı ilerleme | 2 | Bitti |  |  |
| T6 | Duraklat, devam et, iptal et | 2 | Test edildi | ScanTests | Uygulamada iptal 176 ms |
| T7 | Şehir tarama sırasında parça parça kurulsun, kullanıcı boş ekrana bakmasın | 2 | Bitti |  |  |
| T8 | Erişilemeyen klasörler çökme yaratmaz | 2 | Test edildi | ScanTests |  |
| T9 | Hem mantıksal boyut hem diskte kapladığı alan tutulur | 2 | Test edildi | ScanTests | Bağımsız sayaçla karşılaştırıldı |
| T10 | Sembolik bağlar, junction'lar ve bağlama noktaları takip edilmez | 2 | Test edildi | ScanTests |  |
| T11 | Hard link'ler bir kez sayılır, diğerleri "aynı dosyaya bağlı" diye işaretlenir | 2 | Test edildi | ScanTests |  |
| T12 | OneDrive gibi yalnızca bulutta duran dosyalar tanınır, bulut simgesiyle gösterilir, yerel alan toplamına katılmaz | 2 | Test edildi | ScanTests | Bulut özniteliği benzetildi, gerçek OneDrive dosyaları yalnız sayıldı |
| T13 | 260 karakterden uzun yollar, emoji, Türkçe karakter ve garip dosya adları desteklenir | 2 | Test edildi | ScanTests |  |
| T14 | Toplam ile Windows'un gösterdiği dolu alan arasındaki fark ayrı bir kalem olarak gösterilir | 2 | Bitti |  |  |
| T15 | Hariç tutulanlar listesi (klasör, desen) | 2 | Test edildi | ScanTests |  |
| T16 | Son tarama önbellekten hemen açılır, üstünde "2 saat önceki tarama" yazar, arkada yenilenir | 2 | Test edildi | ScanTests |  |
| T17 | (İsteğe bağlı, ileri aşama) NTFS için hızlı tarama | 11 | Bekliyor | yok | Fizibilite yazıldı: HIZLI-TARAMA-T17.md, öneri 1.0'a koymamak |
| S1 | Klasör = mahalle, alt klasör = mahalle içinde ada, dosya = bina | 3 | Bitti |  |  |
| S2 | Yerleşim | 3 | Test edildi | LayoutTests |  |
| S3 | Kararlı yerleşim | 3 | Test edildi | LayoutTests |  |
| S4 | Taban alanı ve yükseklik dosya boyutunu temsil eder | 3 | Test edildi | LayoutTests |  |
| S5 | Çok küçük dosyalar tek tek çizilmez, "küçük dosyalar apartmanı" olarak birleşir | 3 | Test edildi | LayoutTests |  |
| S6 | Dosya türüne göre bina stili ve renk | 3 | Bitti |  |  |
| S7 | Renk modları | 3 | Test edildi | scene.test.ts |  |
| S8 | Renk körlüğüne uygun palet seçeneği | 3 | Test edildi | scene.test.ts |  |
| S9 | Uzaktan bakınca mahalle adı ve boyutu, yaklaşınca dosya adları görünür | 3 | Test edildi | scene.test.ts | Üst üste binmeme testi |
| S10 | Uzaklığa göre detay azaltma (LOD), görünmeyeni çizmeme, `InstancedMesh` | 3 | Bitti |  | 1 milyon düğümde ölçüldü, PERFORMANS.md |
| S11 | Mini harita ve bulunduğun yeri gösteren yol çubuğu (C: > Users > ...) | 3 | Bitti |  |  |
| S12 | 2D plan görünümüne geçiş | 3 | Bitti |  | Klavyeyle de kullanılır |
| S13 | Yanında klasik liste | 3 | Bitti |  |  |
| C1 | Dosya oluşunca vinçli inşaat animasyonu | 8 | Test edildi | LiveTests | Uygulamada denendi: 30.000 dosyalık yoğunlukta en uzun takılma 0,4 sn |
| C2 | Dosya büyüdükçe kat çıkar | 8 | Test edildi | LiveTests | Uygulamada denendi: 30.000 dosyalık yoğunlukta en uzun takılma 0,4 sn |
| C3 | Silinince toz bulutuyla yıkılır | 8 | Test edildi | LiveTests | Uygulamada denendi: 30.000 dosyalık yoğunlukta en uzun takılma 0,4 sn |
| C4 | Taşınınca eski yerinden kalkıp yeni mahalleye gider, yeniden adlandırılınca tabelası değişir | 8 | Test edildi | LiveTests | Uygulamada denendi: 30.000 dosyalık yoğunlukta en uzun takılma 0,4 sn |
| C5 | Çok sayıda değişiklik gelirse (derleme, `npm install`) olayları birleştir, tek tek animasyon oynatma | 8 | Test edildi | LiveTests | Uygulamada denendi: 30.000 dosyalık yoğunlukta en uzun takılma 0,4 sn |
| C6 | İzleme tamponu taşarsa olay kaybolmuştur | 8 | Test edildi | LiveTests | Taşma bir kez gerçek tamponla değil, yol sınırıyla sınandı |
| C7 | Canlı izleme kapatılabilir | 8 | Bitti |  | Küçükken işlemci %0,8 |
| C8 | Gece-gündüz bilgisayarın saatine göre | 8 | Bitti |  | Ekranda görüldü |
| C9 | Mevsim ve hava | 8 | Bitti |  | Hava günün tarihinden seçilir; kar ekranda görüldü, yağmur ve yaprak görülmedi |
| C10 | Minik arabalar ve yayalar | 8 | Bitti |  | Pilde ve düşük kalitede azalır |
| C11 | Disk dolmaya yaklaşınca hava kirlenir | 8 | Bitti |  | Ekranda görüldü |
| C12 | Ses efektleri | 8 | Yapılıyor | yok | Sesler kodla üretilir; kulakla dinlenmedi |
| B1 | Fareyle döndürme, kaydırma, yakınlaşma | 4 | Bitti |  |  |
| B2 | Sokak seviyesinde yürüyüş modu (WASD) | 4 | Bitti |  |  |
| B3 | Anında arama (Ctrl+F) | 4 | Test edildi | FindTests |  |
| B4 | Filtreler | 4 | Test edildi | FindTests |  |
| B5 | Bina kartı | 4 | Test edildi | FindTests |  |
| B6 | Karttan | 4 | Yapılıyor |  | Kart düğmeleri var; Gezgin ve özellikler penceresi elle denenecek |
| B7 | Yer imleri | 4 | Bitti |  |  |
| B8 | Terk edilmiş binalar | 4 | Test edildi | FindTests | Eşik ayarlardan değişir |
| B9 | Windows "son erişim" zamanını her sistemde güncellemez | 4 | Test edildi | FindTests |  |
| B10 | Geliştirici atıkları | 4 | Test edildi | FindTests |  |
| B11 | Bilinen önbellek ve geçici klasörler "geçici konut" olarak işaretlenir | 4 | Test edildi | FindTests |  |
| K1 | Sıra | 7 | Test edildi | TwinTests |  |
| K2 | Silme teklifinden önce tam içerik eşleşmesi zorunlu | 7 | Test edildi | TwinTests |  |
| K3 | Hard link'ler, bulut dosyaları, 0 baytlık dosyalar ve korumalı bölgeler dışarıda kalır | 7 | Test edildi | TwinTests |  |
| K4 | Kopyalar aynı renkle parlar, aralarında ışık köprüsü çizilir | 7 | Bitti | Uygulamada görüldü |  |
| K5 | Hangisinin kalacağını kullanıcı seçer | 7 | Bitti | Uygulamada görüldü |  |
| K6 | Bir grubun bütün kopyaları asla birlikte silinemez | 7 | Test edildi | TwinTests |  |
| K7 | Kazanılacak alan doğru hesaplanır | 7 | Test edildi | TwinTests |  |
| K8 | Tarama düşük öncelikte çalışır, duraklatılabilir, sonuçları önbelleğe alınır | 7 | Test edildi | TwinTests |  |
| D1 | Temizlik sepeti | 6 | Bitti | Uygulamada denendi | Onayda varsayılan düğme İptal |
| D2 | Silmeden önce yerel WPF onay penceresi | 6 | Bitti | Uygulamada denendi | Onayda varsayılan düğme İptal |
| D3 | Bütün silmeler Geri Dönüşüm Kutusu'na gider | 6 | Test edildi | ChangeTests | Gerçek kutuyla, geçici klasörde |
| D4 | Dosya kutuya sığmıyorsa, kutu kapalıysa veya sürücü desteklemiyorsa (ağ sürücüsü, bazı USB'ler) Windows dosyayı kalıcı silebilir | 6 | Test edildi | ChangeTests | Kapalı ve dolu kutu taklit edildi; USB ve ağda denenmedi |
| D5 | Silme anında dosyayı yeniden doğrula | 6 | Test edildi | ChangeTests | Gerçek kutuyla, geçici klasörde |
| D6 | Yolu gerçek hedefine çözüp kontrol et | 6 | Test edildi | ChangeTests | Gerçek kutuyla, geçici klasörde |
| D7 | Yıkılan binalar için "Geri al" | 6 | Test edildi | ChangeTests | Gerçek kutuyla, geçici klasörde |
| D8 | İşlem geçmişi | 6 | Test edildi | StorageTests |  |
| D9 | Kısmi başarısızlık net raporlanır | 6 | Test edildi | ChangeTests |  |
| D10 | OneDrive klasöründeki dosyalar için ayrı uyarı | 6 | Test edildi | StorageTests | Gerçek OneDrive dosyasıyla denenmedi |
| D11 | `.git` klasörleri ve içinde kaydedilmemiş değişiklik olabilecek projeler için ek uyarı | 6 | Test edildi | StorageTests | Gerçek OneDrive dosyasıyla denenmedi |
| D12 | Taşıma seçeneği | 6 | Yapılıyor | ChangeTests | İkinci sürücü olmadığı için uçtan uca denenmedi |
| Y1 | Buralarda silme ve taşıma tamamen kapalıdır | 6 | Test edildi | ProtectionTests |  |
| Y2 | Bu yolları sabit "C:\Windows" diye yazma, sistemden öğren | 6 | Test edildi | ProtectionTests |  |
| Y3 | Görünüm | 6 | Bitti | Uygulamada görüldü |  |
| Y4 | Kontrol çekirdek katmandadır | 6 | Test edildi | ProtectionTests |  |
| Y5 | AppData "dikkat bölgesi"dir | 6 | Test edildi | ProtectionTests |  |
| Y6 | Kullanıcı kendi korumalı klasörlerini ekleyebilir | 6 | Test edildi | ProtectionTests |  |
| Y7 | Kural belirsizse reddet | 6 | Test edildi | ProtectionTests |  |
| Z1 | Tarama sonrası anlık görüntü | 9 | Test edildi | TimeTests | C: için kayıt 196 KB, 96 ms |
| Z2 | Alttaki zaman çubuğuyla geçmişe gidilir, şehir o günkü haline döner | 9 | Bitti |  | Örnek şehirde denendi |
| Z3 | "Geçen aydan beri ne büyüdü?" görünümü | 9 | Test edildi | TimeTests |  |
| Z4 | Disk doluluk grafiği ve basit tahmin | 9 | Test edildi | TimeTests | En az 4 gün ve iki haftalık geçmiş yoksa tahmin gösterilmez |
| Z5 | Saklama kuralı | 9 | Test edildi | TimeTests | C: için kayıt 196 KB, 96 ms |
| Z6 | Şehrin büyümesini hızlandırılmış oynatma | 9 | Bitti |  | Örnek şehirde denendi |
| E1 | Şehir kartı | 10 | Bitti |  | Önizleme görüldü |
| E2 | Kartta dosya ve klasör adları varsayılan olarak gizli | 10 | Bitti |  | Önizleme görüldü |
| E3 | Belediye raporu | 10 | Test edildi | TimeTests | Örnek şehirde görüldü |
| E4 | Rozetler | 10 | Test edildi | CoreTests | Rozet bildirimi uygulamada görülmedi |
| E5 | Şehir temaları | 10 | Bitti |  | Beş tema da görüldü |
| E6 | Fotoğraf modu | 10 | Bitti |  | Önizleme görüldü |
| E7 | Küçük sürpriz | 10 | Bitti |  |  |
| G1 | Her açılışta, ilk açılış dahil, arka planda sürüm kontrolü | 5 | Bitti | Yerel yayın kaynağıyla denendi |  |
| G2 | Uygulama açık kaldıkça 6 saatte bir kontrol | 5 | Bitti | Yerel yayın kaynağıyla denendi |  |
| G3 | Ayarlarda "Sürümü kontrol et" düğmesi | 5 | Yapılıyor | Kod var | Ayar sekmesi elle denenecek |
| G4 | Ayarlarda kurulu sürüm, son kontrol zamanı ve kanal (kararlı / beta) görünür | 5 | Yapılıyor | Kod var | Ayar sekmesi elle denenecek |
| G5 | Yeni sürüm arka planda iner | 5 | Bitti | Yerel yayın kaynağıyla denendi |  |
| G6 | Otomatik güncelleme kapatılabilir, "bu sürümü atla" seçeneği vardır | 5 | Yapılıyor | Kod var | Ayar sekmesi elle denenecek |
| G7 | Yalnızca bu repodan ve HTTPS ile indirilir | 5 | Yapılıyor | Bozuk paket denendi | Yayımlanan 0.1.0 GitHub'daki sürümü denetledi; indirip güncelleme ikinci sürümle denenecek |
| G8 | Uygulamaya GitHub token'ı gömme | 5 | Yapılıyor | Bozuk paket denendi | Yayımlanan 0.1.0 GitHub'daki sürümü denetledi; indirip güncelleme ikinci sürümle denenecek |
| G9 | Bozuk güncellemede geri dönüş | 5 | Test edildi | GuardTests | Gerçek paketle de denendi |
| G10 | G9 kontrolü ana uygulama hiç açılamasa bile çalışmalı | 5 | Test edildi | GuardTests | Gerçek paketle de denendi |
| G11 | Veritabanı şeması sürümlü olsun, geçişler işlem (transaction) içinde yapılsın | 5 | Test edildi | StorageTests |  |
| G12 | Güncelleme sonrası bir kez "Yenilikler" kartı | 5 | Bitti | Gerçek paketle görüldü |  |
| W1 | Markalı, sade, TR/EN sihirbaz | 5 | Bitti | Gerçek paketle denendi |  |
| W2 | Konum seçimi, gereken alan ve boş alan | 5 | Bitti | Gerçek paketle denendi |  |
| W3 | Bileşenler ve boyutları | 5 | Bitti | Gerçek paketle denendi |  |
| W4 | Gerçek ilerleme, o anki işlem ve kalan süre | 5 | Bitti | Gerçek paketle denendi |  |
| W5 | Sihirbaz açılırken daha yeni bir sürüm var mı diye bakar, varsa onu kurmayı önerir | 5 | Yapılıyor | Kod var | Yayımlanmış sürüm olmadan denenemez |
| W6 | Varsayılan kurulum kullanıcıya özel, yönetici izni istemez | 5 | Bitti | Gerçek paketle denendi |  |
| W7 | İptal veya hata durumunda yarım kalan kurulumu geri alır | 5 | Bitti |  | Kurulum yarıda iptal edildi: klasör, kısayol ve kayıt kalmadı; kurulum hatası durumu denenmedi |
| W8 | WebView2 Runtime yoksa resmi kaynaktan kurar | 5 | Yapılıyor | Kod var | İptal ve WebView2 olmayan bilgisayar denenmedi |
| W9 | Kaldırırken ayar ve geçmişin silinip silinmeyeceğini sorar | 5 | Bitti | Gerçek paketle denendi |  |
| W10 | Velopack'in hazır kurulumu sihirbaz ekranı sunmayabilir | 5 | Bitti | Gerçek paketle denendi |  |
| W11 | Kod imzası yoksa SmartScreen "bilinmeyen yayıncı" uyarısı çıkabilir | 5 | Bitti |  | README'lerde anlatıldı; uyarının kendisi yayımlanmış dosyada görülmedi |
| A1 | İlk açılış turu | 10 | Bitti |  |  |
| A2 | Türkçe ve İngilizce arayüz | 1 | Bitti | CoreTests |  |
| A3 | Açık, koyu ve sistem teması | 1 | Bitti | CoreTests |  |
| A4 | Kalite seviyeleri | 10 | Bitti |  | Kalite yavaşlayınca düşüp hızlanınca çıktı; pil ayarında 49 yerine 29 kare çizildi, gerçek pilde denenmedi |
| A5 | Pilde kare hızı ve animasyonlar düşer | 10 | Bitti |  | Kalite yavaşlayınca düşüp hızlanınca çıktı; pil ayarında 49 yerine 29 kare çizildi, gerçek pilde denenmedi |
| A6 | Klavyeyle tam kullanım, ekran okuyucu etiketleri, %100–%200 ölçek, "hareketi azalt" ayarına saygı | 10 | Bitti |  | Etiketler, klavye ve %100-%200 ölçek denetlendi; gerçek ekran okuyucuyla denenmedi |
| A7 | Tek örnek | 1 | Bitti |  | Tepsideki pencere de öne gelir |
| A8 | Tepsi simgesi (isteğe bağlı, varsayılan kapalı) | 10 | Bitti |  | Simgenin kendisi görünmeyen masaüstünde görülemedi |
| A9 | Ayarları dışa ve içe aktarma | 10 | Test edildi | CoreTests | İçe aktarma korumaları kaldıramaz |
| A10 | Hata ekranı | 10 | Bitti |  | CoreTests maskeleme |
| A11 | Hakkında ekranı | 10 | Bitti |  |  |

## 0.1.0'dan sonra eklenenler

| Özellik | Durum | Test | Not |
|---|---|---|---|
| Temizlik sihirbazı, "yer aç" hedefi, boş klasörler | Test edildi | CleanTests, scene.test | C: diskinde öneri listesi görüldü, hiçbir şey silinmedi |
| Az yer uyarısı, haftalık özet | Test edildi | CleanTests | Özet penceresi uydurma veriyle görüldü; tepsi balonu görülemedi |
| Benzer fotoğraflar | Test edildi | ReportTests | C: diskinde 1.367 fotoğrafta 33 grup |
| Kullanılmayan programlar | Test edildi | ReportTests | Son açılış Windows'un Başlat menüsü kaydından gelir; Mağaza uygulamaları listede yok |
| Rapor: PDF ve Excel | Test edildi | ReportTests | İki dosya da kaydedildi; Excel dosyası Excel'in kendisinde açılmadı |
| Önizleme: fotoğraf, video, metin | Test edildi | PeekTests | Uygulamada denendi |
| Sağ tık menüsü, drone turu, turun videosu | Bitti | | Uygulamada denendi: 27 saniyelik tur, MP4 |
| Oyun kolu | Bitti | | Taklit kolla denendi, gerçek kolla denenmedi |
| Parklar, yaya geçitleri, tramvay | Test edildi | scene.test | Uygulamada görüldü |
| Liman ve havaalanı | Test edildi | LiveTests | Geliş animasyonu görüldü; gerçek bir indirmeyle uçtan uca denenmedi |
| Mevsimler, özel günler | Test edildi | scene.test | Tarih değiştirilerek görüldü |
| Çöl, uzay üssü, orta çağ temaları | Bitti | scene.test | Uygulamada görüldü |
| Araba sürme | Test edildi | scene.test | Uygulamada denendi |
