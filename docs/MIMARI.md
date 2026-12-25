# Mimari

```
disk ──> Scanning ──> DiskTree (Core) ──> Layout ──> ikili paket ──> city-web (Three.js)
                          │                                             │
                Storage, Duplicates, Operations  <── düğüm kimliği ─────┘
```

- **Core** Windows'u ve arayüzü bilmez: ağaç modeli, türler, kurallar, metinler.
- **Scanning** klasörü tek geçişte `GetFileInformationByHandleEx` ile okur; dosyaları tek tek açmaz. Bu yüzden bulut dosyaları inmez.
- **Layout** planı C# tarafında hesaplar. Sahne yalnız çizer.
- **Operations** silme ve taşımanın tek kapısıdır. Korumalı yol denetimi buradadır, arayüz atlansa da çalışır.
- **App** WPF penceresi, onay diyalogları ve WebView2 köprüsü.
- **city-web** hiçbir zaman yol göndermez, yalnız düğüm kimliği gönderir.

## Büyük veri

Binalar JSON ile değil WebView2 paylaşımlı tamponuyla gider (`CreateSharedBuffer`, `PostSharedBufferToScript`). Belgelenmiş sınır 2 GB'tır; bizim paketlerimiz birkaç MB kalır. Sahne işi bitince `releaseBuffer` çağırır.

## Boyut formülü (S4)

- Taban alanı, kendi mahallesi içinde dosya boyutuyla **doğru orantılıdır**.
- Yükseklik doğrusal **değildir**: `h = 0,6 + 0,65 · log2(1 + MB)^1,25`. Aksi halde 50 GB'lık bir dosya yanında 1 GB'lık dosya görünmezdi. Ekrandaki açıklama bunu söyler.
- En yüksek bina şehrin kenarının %16'sından alçaksa bütün yükseklikler aynı oranda (en çok 8 kat) büyütülür. Yalnız küçük dosya içeren bir klasör böylece dümdüz görünmez, sıra ve oran korunur.

## Tarama doğrulaması

25 Aralık 2026'da `tools/olcum.cs` sonucu, uygulamadan bağımsız yazılmış bir sayaçla (Python, `os.lstat`) karşılaştırıldı.

| Klasör | Dosya | Mantıksal boyut | Fark |
|---|---|---|---|
| Program Files | 53.209 | 5.846.329.102 | 0 bayt. `robocopy /L` de 53.209 dosya, 7.067 klasör ve 2 erişilemeyen klasör buldu |
| Program Files (x86) | 10.405 | 3.377.349.888 | 0 bayt |

- Bağımsız sayaç bağları da dosya saydığı için dosya sayısı 1 ve 2 fazla çıkar.
- `robocopy` hard link'leri her yolda yeniden sayar, bu yüzden toplamı daha büyüktür.
- Windows'un dolu gösterdiği alanla tarama toplamı arasındaki fark "erişilemeyen ve sistem alanı" olarak ekranda yazar.
