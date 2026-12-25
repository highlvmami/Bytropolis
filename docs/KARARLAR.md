# Kararlar

Önemli kararlar, nedenleri ve geri almanın maliyeti. En yeni en altta.

## K-01 Kurulum sihirbazı: kendi WPF sihirbazımız, içinde Velopack (W10)

| Seçenek | Artı | Eksi |
|---|---|---|
| (a) Velopack `Setup.exe --silent --installto` çağıran WPF sihirbazı | Bütün ekranlar bizim, TR/EN, bileşen seçimi, güncelleme bozulmaz | Sihirbazı biz yazıp sınıyoruz |
| (b) Velopack `--msi` | Hazır, kurumsal kurulum | Bileşen seçimi, sürüm kontrolü ve marka sınırlı |
| (c) Inno Setup | Olgun sihirbaz | Velopack'in dizin düzenini ve kaldırma kaydını elle taklit etmek gerekir, güncelleme kırılabilir |

**Seçim: (a).** Sihirbaz .NET Framework 4.8 hedefler. Bu çalışma ortamı Windows 10 22H2 ve 11'de hazır gelir, sihirbaz bu yüzden küçük kalır ve ek kurulum istemez.
Kaynak: <https://docs.velopack.io/packaging/installer>, <https://docs.velopack.io/packaging/operating-systems/windows>

## K-02 Bozuk güncellemede geri dönüş (G9, G10)

Velopack önceki sürüme inmeyi destekler ama "yeni sürüm sağlıklı açıldı mı?" sorusunu sormaz, kendiliğinden geri dönmez (<https://docs.velopack.io/integrating/specific-version>). Eksik parça küçük bir başlatıcıdır:

1. Paketin ana programı `Bytropolis.exe`, yani başlatıcıdır (.NET Framework 4.8, bağımlılığı yok). Asıl uygulama yanında `Bytropolis.App.exe` olarak durur.
2. Güncellemeden önce uygulama ayarları ve veritabanını yedekler, kurulu sürümün tam paketini `BytropolisData\guard` altına koyar.
3. Başlatıcı her açılışta denemeyi `guard\state.txt` dosyasına yazar (başlatıcı .NET Framework olduğu için JSON kitaplığı taşımaz, düz satırlar yeter). Uygulama penceresi ve sahnesi açılınca "sağlıklı" işareti koyar.
4. İşaretsiz iki açılıştan sonra başlatıcı yedeği geri yükler, saklanan paketi `Update.exe apply` ile kurar ve bozuk sürümü engelli listesine yazar.
5. Yeni paketteki başlatıcı da bozuk olabilir. Bu yüzden güncellemeyi **eski sürümün** `guard` altındaki başlatıcı kopyası uygular ve ilk açılışları o izler.

## K-03 Uygulama kendi çalışma ortamıyla gelir

`win-x64`, self-contained. Paket büyür, ama kullanıcı ayrıca .NET kurmaz ve bir çalışma ortamı güncellemesi uygulamayı bozamaz.

## K-04 Kararlılık ile belirlilik (S2, S3)

"Aynı veri aynı şehir" ile "küçük değişiklik şehri karıştırmasın" çelişebilir. Sıfırdan kurulan plan yalnızca veriye bağlıdır. Canlı değişikliklerde ise var olan plan korunur, yalnız oranlar değişir; bir mahalle okunmayacak kadar incelirse sadece o mahalle yeniden planlanır.

## K-05 Tek metin kaynağı

TR ve EN metinler tek dosyada, `Bytropolis.Core/Text/texts.tsv` içinde yan yana durur; biri eksik kalamaz. WPF, web sahnesi ve sihirbaz aynı dosyayı kullanır.

## K-06 Paket sürümleri

.NET 10 LTS üzerinde kalındığı için `Microsoft.Extensions.*` ve `Microsoft.Data.Sqlite` 10.x serisindedir; 11.x yayımlanmış olsa da LTS ile aynı destek takvimi tercih edildi.

## K-07 Görsel yön: minyatür maket

Aşama 3 öncesi iki yön gösterildi: (A) ahşap tabla üstünde sıcak renkli minyatür maket, (B) cam ve gri tonlu modern şehir. Seçim yapılmadığı için önerilen (A) varsayılan oldu. (B) silinmedi, "Modern" teması olarak ayarlarda durur; varsayılanı değiştirmek tek satırdır.

## K-08 Çok küçük dosya sınırı (S5)

Şehrin toplam boyutunun milyonda birinden küçük dosyalar apartmana girer. Dosya sayısı kalite seviyesinin bina sınırını aşarsa sınır yükselir. Apartman yaklaşınca açılır ve içindeki en büyük 600 dosyayı gösterir.

## K-09 Kutuya sığma denetimi

`SHFileOperation` ve `IFileOperation` kutuya koyamadığı dosyayı kalıcı silebilir. Bu yüzden üç kat denetim var: önce sürücü türü, kutu ayarı ve sınırı okunur; sonra Windows'un `PreDeleteItem` bildirimi "kutuya gitmiyor" derse işlem iptal edilir; en son dosyanın kutudaki kopyası aranır. Kutu zaten doluysa da reddedilir, çünkü Windows yer açmak için eski öğeleri kalıcı silerdi.

## K-10 Her öğe ayrı işlemdir

Silme ve taşıma toplu değil öğe öğe yapılır. Biraz daha yavaştır, ama biri takılınca hangisinin gittiği kesin bilinir ve her öğe silinmeden hemen önce yeniden doğrulanır.

## K-11 Kopya aramasının dışında kalanlar

Şartnamedekilere ek olarak uygulama verisi (AppData), `node_modules` gibi yeniden üretilebilir çıktılar, önbellekler ve `.git` içi aranmaz. Oradaki kopyalar bilerek vardır; teki silinirse program ya da proje bozulur. 64 KB'tan küçük dosyalar da aranmaz, listeyi doldurup neredeyse hiç yer kazandırmazlar. İkisi de ekranda yazar.

## K-12 Son kopya kuralı sonuçlar açıkken geçerlidir

Arama bir grubu gösterdiği sürece grubun son kopyası tek başına da, klasörüyle birlikte de silinemez. Yoksa kural iki ayrı silmeyle aşılabilirdi. Kullanıcı kopya sonuçlarını kapatırsa dosya yeniden sıradan bir dosya olur.

## K-13 İzleme olayın türüne güvenmez

Windows'un "oluştu, değişti, silindi" bilgisi sırasız ve eksik gelebilir. Olaydan yalnız yol alınır, ne olduğuna diskin o anki haline bakılarak karar verilir. Aynı dosya kimliği başka yerde görünürse taşınmış sayılır.

## K-14 İzleme taşarsa ağacın tamamı yeniden taranır

Windows taşmanın hangi klasörde olduğunu söylemez. Tek klasörü tarayıp geçmek olayı sessizce atlamak olurdu. Taşma sürüyorsa taramalar en az 60 saniye arayla yapılır.

## K-15 Anlık görüntüde ne saklanır

Ayardaki sınırdan (varsayılan 10 MB) büyük dosyalar ve bunun onda birinden büyük klasörler adıyla saklanır; kalanlar klasör başına tek toplamdır. Toplamlar kuruşu kuruşuna tutar. 660 bin dosyalık bir diskin kaydı 200 KB'tır. Küçük klasör taranırsa sınır kendiliğinden düşer.

## K-16 Doluluk tahmini

Son 100 günün günlük değerlerinden düz bir çizgi geçirilir. En az dört ayrı gün ve iki haftalık geçmiş yoksa tahmin gösterilmez, doluluk azalıyorsa "yakın zamanda dolmaz" denir.

## K-17 Benzer fotoğraf nasıl anlaşılır

Windows'un küçük resmi 9 × 9 bölgeye indirilir, her bölgenin komşusundan aydınlık olup olmadığı 128 bitlik bir iz olur. En çok 14 bit fark ve yakın ortalama renk benzer sayılır. Herkes grubun ilkine benzemek zorundadır; zincirleme benzerlikle ilgisiz fotoğraflar birleşmez. Boyutu bile aynı olanlar İkiz kuleler'e bırakılır. Bu bir tahmindir, onun için hiçbir şey kendiliğinden sepete girmez.

## K-18 Programın son açılışı

Windows'un Başlat menüsü kaydı (UserAssist) okunur. Kaydı olmayan program "kullanılmıyor" diye gösterilmez, ayrı bir başlıkta durur: sürücüler ve arka planda çalışanlar orada iz bırakmaz. Bytropolis program kaldırmaz.

## K-19 Önizleme ve kopya arama iz bırakmaz

Dosyayı okumak son erişim zamanını değiştirir ve dosya "yeni kullanılmış" görünürdü. Bu yüzden içerik, zamanı güncellemeyen bir tutamaçla okunur.

## K-20 Bakılmayan şehir kapanır

Belleğin çoğu WebView2'nindir ve uygulama tepsideyken bir işe yaramaz. Pencere 30 saniye tepside ya da 10 dakika küçültülmüş kalınca tarayıcı kapatılır, açılınca şehir çekirdekten yeniden yollanır. Bedeli: dönüşte bir ile dört saniye beklenir ve kamera başa döner. Küçültmede süre uzundur, çünkü kısa süre küçültüp dönen kişi yerini kaybetmemelidir.
