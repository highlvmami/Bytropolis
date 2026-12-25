# Elle test listesi

Otomatik testlerin yapamadığı denemeler. Her sürümden önce geçilir. İşaretli satırlar en az bir kez gerçekten denendi; işaretsizler **henüz denenmedi**.

Silme ve taşıma denemelerini yalnız kendi oluşturduğun boş bir klasörde yap.

## Kurulum ve güncelleme

- [x] Sihirbazla kurulum, sessiz kurulum, kaldırma
- [x] Kurulumu yarıda iptal: klasör, kısayol ve kayıt kalmaz
- [x] Yerel paketle güncelleme, bozuk paket, açılmayan sürüm ve geri dönüş
- [ ] Yayımlanmış sürümden güncelleme (GitHub Release çıkınca)
- [ ] Sihirbaz daha yeni bir sürüm olduğunu söyler ve onu kurmayı önerir
- [ ] "Bu sürümü atla" seçilen sürüm bir daha sorulmaz
- [ ] WebView2 olmayan bilgisayarda kurulum
- [ ] İnternet yokken kurulum ve güncelleme denetimi
- [ ] SmartScreen uyarısı README'de anlatıldığı gibi mi
- [ ] Temiz bir Windows'ta (sanal makine veya başka bilgisayar) kurulum

## Tarama

- [x] C: sürücüsünün tamamı
- [ ] USB bellek; tarama sırasında ve canlı izlenirken çıkarmak
- [ ] Mekanik disk (HDD)
- [ ] Ağ sürücüsü
- [ ] OneDrive: yalnız bulutta duran dosyalar inmemeli
- [ ] Gezgin'den klasör sürükleyip bırakma

## Silme, taşıma, geri alma

- [x] Deneme klasöründe silme ve geri alma
- [ ] Başka sürücüye taşıma, uçtan uca (iki sürücü gerekir)
- [ ] Geri Dönüşüm Kutusu kapalı sürücüde silme reddedilir
- [ ] Hedef sürücü doluyken taşıma

## Kart ve menüler

- [ ] Gezgin'de göster, Özellikler, Yolu kopyala
- [ ] Gezgin sağ tık menüsünden açma
- [ ] Şehir kartını PNG olarak kaydetme
- [ ] Ayarları dışa ve içe aktarma pencereleri
- [ ] "Geçmişi sil" düğmesi

## Canlı şehir ve zaman makinesi

- [x] Oluşturma, büyütme, ad değiştirme, taşıma, silme; art arda 30.000 dosya
- [ ] Gerçek bir `npm install`
- [ ] Gece yarısını açıkken geçirmek: yeni günün anlık görüntüsü alınır
- [ ] Birkaç gün kullandıktan sonra büyüme ve doluluk tahmini

## Görünüm, ses, erişilebilirlik

- [x] %100, %150, %200 ölçek ve küçük pencerede taşan düğme yok
- [x] Bütün düğme ve alanların ekran okuyucu adı var
- [ ] Ekran Okuyucusu (Narrator) ile bir dosyayı bulup sepete koymak
- [x] Yalnız klavyeyle bul, karta geç, sepete koy, sepeti aç (örnek şehirde)
- [ ] Farklı ölçekli iki ekran arasında pencereyi taşımak
- [ ] Sesleri kulakla dinlemek
- [ ] Pilde çalışırken kare hızının düşmesi
- [ ] Harici ekran kartında Yüksek kalite
- [ ] Tepsi simgesi ve menüsü
- [ ] Bilgisayar açılınca tepside başlama
- [ ] Gerçek oyun koluyla gezmek
- [ ] İndirilenler'e gerçek bir dosya inince gemi ya da uçağın gelmesi
- [ ] Excel raporunu Excel'de açmak
- [ ] Az yer uyarısının tepsi balonu
- [ ] Tepside 30 saniyeden uzun kalan pencerenin simgeden açılması (küçültme yolu denendi)
