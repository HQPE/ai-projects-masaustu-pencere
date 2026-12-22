# 🪟 Pencere Havası

Masaüstünde duran küçük bir piksel pencere. **Dışarıda hava nasılsa pencerede de öyle:** yağmur yağıyorsa camdan damlalar süzülür, kar yağıyorsa çatılar beyazlar, akşam olunca evlerin ışıkları yanar.

Kurulum gerektirmez: Windows'ta hazır gelen PowerShell ve .NET ile çalışır. [Saksı](https://github.com/HQPE/ai-projects-masaustu-bitki), [Simit](https://github.com/HQPE/ai-projects-masaustu-kedi) ve [Akvaryum](https://github.com/HQPE/ai-projects-masaustu-akvaryum)'un kardeşi.

![Güneş, gün batımı, yağmur, fırtına, kar ve gece](docs/pencere.png)

## ⚡ Kullanım

1. **`Pencere.vbs`** dosyasına çift tıkla.
2. Şehrini yazıp **Ara**'ya bas, listeden seç.

- **Taşı:** sürükleyip istediğin yere bırak.
- **Loki'yi sev:** pencereye tıkla.
- **Menü:** pencereye ya da sağ alttaki simgeye sağ tıkla. Kapatmak için **Çıkış**.

> `Pencere.bat` de aynı işi yapar ama bir an konsol penceresi açar.

## 🌦️ Pencerede neler olur?

| Dışarıda | Pencerede |
|---|---|
| **Yağmur** | Camda damlalar büyür ve aşağı süzülür |
| **Kar** | Çatılar ve pervaz beyazlar |
| **Fırtına** | Şimşek çakar, Loki irkilir |
| **Sis** | Karşıdaki binalar silikleşir |
| **0 °C ve altı** | Camın köşeleri buz tutar |
| **12 °C altı** | Bacalar tüter |
| **Rüzgâr** | Bulutlar hızlanır, yağmur eğik yağar |
| **Akşam** | Sokak lambası ve evlerin ışıkları yanar |
| **Gece** | Yıldızlar ve ayın o geceki hali görünür |

Güneş, şehrindeki gerçek doğuş ve batış saatlerine göre hareket eder. Loki 23:00 ile 07:00 arasında uyur.

## ⚙️ Menü

Şimdi yenile, şehir seç, boyut, Loki, her zaman üstte, tıklamalar içinden geçsin, Windows açılınca başlat, konumu sıfırla. **Başka havayı dene** seçeneği istediğin havayı bir dakika gösterir.

Tam ekran oyun veya film açılınca pencere gizlenir.

## 🔒 Gizlilik

Hava durumu 20 dakikada bir [Open-Meteo](https://open-meteo.com/)'dan alınır. Oraya yalnızca aradığın şehrin adı ve seçtiğin şehrin konumu gider; bilgisayarının konumuna bakılmaz. Üyelik ya da anahtar gerekmez.

Ayarlar `%APPDATA%\PencereMasaustu\ayarlar.txt` dosyasında saklanır, hatalar `pencere-hata.log` dosyasına yazılır.

## 🧠 Nasıl çalışır?

- `Pencere.cs`, Windows'ta hazır gelen C# derleyicisiyle `pencere.ps1` tarafından açılışta derlenir.
- Pencere odak çalmaz.
- Bütün çizimler dosya kullanmadan kodla üretilir.

## Lisans

Kod MIT lisanslıdır. Hava durumu verisi: [Open-Meteo.com](https://open-meteo.com/), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
