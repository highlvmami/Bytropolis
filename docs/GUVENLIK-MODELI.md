# Güvenlik modeli

Bytropolis kullanıcının dosyalarını gösterir ve isterse Geri Dönüşüm Kutusu'na gönderir. En kötü sonuç, istenmeyen bir dosyanın kaybolmasıdır. Tasarım buna göre kuruldu: **emin olunamayan her durumda işlem yapılmaz.**

## Kim neye karar verir?

| Katman | Yapabildiği | Yapamadığı |
|---|---|---|
| Sahne (WebView2, JavaScript) | Düğüm numarası göndermek, sepete ekleme istemek | Yol göndermek, dosya okumak, silmek, onay vermek, internete çıkmak |
| WPF penceresi | Onay almak | Denetimi atlamak |
| `Bytropolis.Operations` | Silmek, taşımak, geri almak | Kalıcı silmek (böyle bir çağrı yok) |

Sahne ele geçirilse bile yapabileceği en fazla şey sepete öğe eklemektir. Onay penceresi sahnenin dışındadır, tam listeyi gösterir ve varsayılan düğmesi İptal'dir.

## Bir öğe silinmeden önce

1. **Yol tek biçime getirilir.** Ağ yolu, aygıt yolu, veri akışı (`dosya:akış`), sonunda boşluk ya da nokta olan klasör adları reddedilir.
2. **Yasak bölge denetimi** iki kez yapılır: yazıldığı haliyle ve diskteki gerçek yerine çözülmüş haliyle. Junction, sembolik bağ, 8.3 kısa ad, `SUBST` ve `\\?\` bu yüzden korumayı atlatamaz. Bağın kendisine de dokunulmaz.
3. **Başka Windows kurulumları** adından değil `System32\ntoskrnl.exe` dosyasından tanınır.
4. **Aynı dosya mı?** Dosya kimliği, boyut ve tarih taramadakiyle karşılaştırılır. Klasörün içi baştan okunur; tek bir dosya eklenmiş ya da değişmişse klasöre dokunulmaz.
5. **Okunamayan** ya da yalnız bulutta duran bir şey içeren klasör reddedilir.
6. **Geri Dönüşüm Kutusu** bu sürücüde var mı, açık mı, yer var mı? Ayar okunamıyorsa cevap hayırdır.
7. İşlem sırasında Windows "kutuya gitmeyecek" derse iptal edilir.
8. Sonunda dosyanın kutudaki kopyası aranır. Bulunamazsa kullanıcıya açıkça söylenir.

Sonuç, işlemden **önce** açılan geçmiş kaydına yazılır. Uygulama yarıda kapanırsa neyin yarım kaldığı görünür.

## Yasak bölgeler

Windows, Program Files, ProgramData, sürücü kökü, profil kökleri ve bilinen klasörlerin kökleri, `$Recycle.Bin`, `System Volume Information`, önyükleme ve kurtarma dosyaları, sayfa dosyaları, Bytropolis'in kendi klasörleri. Yerler sistemden öğrenilir. Bir yasak bölgeyi içeren üst klasör de yasaktır. Kullanıcı yeni klasör ekleyebilir, yerleşik olanları kaldıramaz.

## Taşıma

Kopya önce geçici bir adla yazılır, SHA-256 ile aslıyla karşılaştırılır, ancak ondan sonra asıl adını alır ve eskisi kutuya gider. İçinde bağ olan klasör taşınmaz. Hedefte aynı adda bir şey varsa üstüne yazılmaz.

## Geri alma

Yalnız Geri Dönüşüm Kutusu içindeki bir `$R…` kaydı geri alınabilir. Eski yerde başka bir şey varsa üstüne yazılmaz.

## Güncelleme

Paketler yalnız bu GitHub deposundan HTTPS ile iner ve SHA-256 özeti doğrulanmadan kurulmaz. Uygulamada GitHub anahtarı yoktur. İki kez açılamayan sürüm geri alınır.

## Bilinen sınırlar

- **Son an yarışı:** 4. adım ile Windows'un işlemi arasında çok kısa bir süre var. Aynı hesapla çalışan başka bir program tam o anda bir üst klasörü bağla değiştirirse denetim eskimiş olur. Böyle bir program zaten dosyaları kendisi silebildiği için ek bir yetki kazanmaz. Dosya yine kutuya gider.
- **Kod imzası yok.** Paketin özeti doğrulanır, ama GitHub hesabı ele geçirilirse sahte sürüm yayımlanabilir.
- Dosya içindeki tarih geriye alınarak ve boyut korunarak yapılan bir değişiklik klasör denetiminde fark edilmez. Kopya silmede içerik ayrıca okunur.
- Uygulama yönetici olarak çalışmak için tasarlanmadı ve bunu istemez.
