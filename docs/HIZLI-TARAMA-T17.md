# T17: NTFS için hızlı tarama, fizibilite

**Öneri: 1.0'a koyma.** Kazancı var ama küçük; karşılığında yönetici izniyle çalışan ikinci bir program gelir.

## Nasıl çalışır

NTFS her dosyanın kaydını `$MFT` dosyasında tutar. Diski klasör klasör gezmek yerine bu tek dosya baştan sona okunursa ad, üst klasör, boyut ve tarihler çok daha az okumayla çıkar. Bilinen iki yol var:

| Yol | Ne verir | Eksiği |
|---|---|---|
| `FSCTL_ENUM_USN_DATA` | Ad, üst klasör, öznitelik | Boyut ve tarih yok; her dosya ayrıca açılır, kazanç erir |
| `$MFT`'yi sürücüden ham okumak | Hepsi | Biçimi kendimiz çözeriz: parçalı kayıtlar, `$ATTRIBUTE_LIST`, sıkıştırılmış ve seyrek dosyalar, hard link'ler |

İkisi de sürücüyü (`\\.\C:`) açmayı gerektirir. Windows bunu yalnız yöneticiye verir. NTFS dışında (exFAT, ReFS, ağ, bulut) çalışmaz, yani bugünkü tarama her durumda kalır.

## Ne kazandırır

Bu bilgisayarda C: sürücüsünün 665 bin dosyası bugünkü taramayla 14–31 saniye sürüyor. Benzer araçların yayımladığı sürelere bakılırsa MFT okuma birkaç saniyeye iner. **Bu bir tahmindir, bu projede ölçülmedi**: ölçmek yönetici izni ister.

Kullanıcı bu farkı az hisseder. Şehir önbellekten açılır, tarama arkada yenilenir ve canlı izleme şehri taze tutar. Fark ilk taramada ve HDD'lerde belirgindir.

## Bedeli

- **Güvenlik:** Yönetici izniyle çalışan her süreç saldırı yüzeyidir. Ham sürücü okuyan süreç, kullanıcının açamadığı dosyaların adlarını da görür. Sonuç, kullanıcının yetkisine göre ayrıca süzülmelidir.
- **Güven:** Uygulama bugün hiçbir yerde yönetici izni istemiyor. İmzasız bir programın UAC penceresi açması kullanıcıyı haklı olarak ürkütür.
- **Doğruluk:** Ayrıştırıcıdaki hata yanlış boyut gösterir; silme kararı buna bakılarak verilir.
- **İş:** Ayrıştırıcı, yardımcı süreç, iki süreç arası iletişim, iki taramanın aynı sonucu verdiğini gösteren testler.

## Yine de yapılırsa

1. `Bytropolis.Fast.exe`: ayrı, küçük, yalnız okuyan süreç. `asInvoker` olan ana uygulamadan `runas` ile, yalnız kullanıcı düğmeye basınca açılır. Varsayılan kapalıdır.
2. Yazma, silme ve ağ kodu içermez. Yalnız sürücü harfi alır, adlı kanaldan yalnız ağacı gönderir ve kapanır.
3. Ana uygulama gelen veriyi güvenilmez sayar: boyutu sınırlar, yolları doğrular.
4. Silme öncesi denetimler bugünkü gibi dosyanın kendisine bakar, MFT sonucuna güvenmez.
5. Kabul ölçütü: aynı sürücüde iki tarama arasında açıklanamayan fark olmaması.

Kod imzası alınırsa ve kullanıcılardan "ilk tarama yavaş" geri bildirimi gelirse yeniden değerlendirilmeli.
