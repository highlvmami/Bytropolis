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
- Yükseklik doğrusal **değildir**: `h = 0,6 + 2,6 · log2(1 + MB)^1,25 / 4`. Aksi halde 50 GB'lık bir dosya yanında 1 GB'lık dosya görünmezdi. Ekrandaki açıklama bunu söyler.
