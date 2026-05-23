# Faz-3: PAS Modeller İçin Veri/Kütüphane Araştırma Raporu

📅 Tarih: 2026-05-23

---

## #10 Weibull + Frank's Copula 🟢 UYGULANABİLİR

### Kütüphane Durumu
| Kütüphane | Durum | Not |
|-----------|-------|-----|
| **Numerics.NET** | ✅ WeibullDistribution var | `new WeibullDistribution(shape, scale)` — PDF, CDF, Sample |
| **MathNet.Numerics** | ✅ Weibull var | `MathNet.Numerics.Distributions.Weibull` |
| Frank's Copula | 🔧 Kendi implementasyon | Formül basit: C(u,v)=−1/κ·ln(1+(e⁻ᵏᵘ−1)(e⁻ᵏᵛ−1)/(e⁻ᵏ−1)) |

### Uygulama Yolu
- **Weibull gol süreci**: MathNet.Numerics.Weibull kullanarak gol süreleri modelle
- **Frank's Copula**: κ parametresi ile korelasyon — kendi sınıfımızda implemente et (~50 satır)
- **Alternatif**: Numerics.NET (commercial, $999/yıl) yerine MathNet.Numerics (open source) tercih et
- MathNet.Numerics zaten projede NuGet olarak eklenebilir

### Zorluk seviyesi: ⭐⭐⭐ (orta-yüksek, formül karmaşık)

---

## #11 Dinamik Durum Modelleri (Kalman Filter) 🟢 UYGULANABİLİR

### Kütüphane Durumu
| Kaynak | Durum | Not |
|--------|-------|-----|
| **MathNet.Filtering** | ✅ NuGet paketi | Kalman filter hazır implementasyon |
| **Kendi implementasyon** | 🔧 Basit | 100-150 satır C# |
| **Accord.NET** | ⚠️ Deprecated | Eskidi, önerilmez |

### Uygulama Yolu
- **MathNet.Filtering.Kalman** paketi: `dotnet add package MathNet.Filtering`
- Veya kendi basit Kalman filter'imizi yazalım:
  - State: takım gücü (attack + defense)
  - Prediction step: τ (tau) ile drift ekle
  - Update step: maç sonucu ile düzelt
- Brown hareketi (random walk) de aynı framework'te

### Zorluk seviyesi: ⭐⭐ (düşük-orta, linear algebra bilgisi yeterli)

---

## #20 GAP Rating 🟡 KISMEN UYGULANABİLİR (veri sınırlı)

### Veri İhtiyacı
- Şut sayısı (home/away)
- Korner sayısı
- Pas sayısı / isabetli pas
- Topa sahip olma yüzdesi

### Veri Kaynağı
| Kaynak | Durum | Not |
|--------|-------|-----|
| **Fotmob HTML scraping** | 🟡 Sınırlı | Maç detay sayfasında possession, shots, shotsOnTarget var |
| **Fotmob API (gizli)** | 🔴 Yasak | robots.txt'de `/api/*` yasak |
| **Mevcut scraper genişletme** | 🟡 Yapılabilir | `fotmob_scraper.py`'ye istatistik çekme eklenebilir |

### Uygulama Yolu
- Fotmob maç detay sayfasından (örn: fotmob.com/tr/matches/{id}) HTML parse:
  - `data-testid="possession"` → possession %
  - `data-testid="shots"` → total shots
  - `data-testid="shotsOnTarget"` → shots on target
  - `data-testid="corners"` → corners
- Python scraper'a `fetchMatchStats(matchId)` metodu ekle
- C# tarafında `IScraperService` implementasyonuna `FetchMatchStatsAsync` ekle
- **Sınırlama**: Tüm maçlarda istatistik olmayabilir, sadece büyük liglerde var

### Zorluk seviyesi: ⭐⭐⭐ (scraper genişletme + model implementasyonu)

---

## #23 xG Modelleri 🟡 VERİ VAR AMA İŞ YÜKSEK

### Veri Kaynakları
| Kaynak | Durum | Açıklama |
|--------|-------|----------|
| **StatsBomb Open Data** | ✅ Ücretsiz | GitHub: `statsbomb/open-data` — La Liga, Premier League, World Cup |
| **WyScout** | 🔴 Ücretli | ~€5K+/yıl |
| **Opta** | 🔴 Ücretli | Enterprise anlaşma gerekli |
| **Understat** | 🟡 Web scraping | xG verileri HTML'de var (understat.com) |
| **FBref** | 🟡 Web scraping | StatsBomb verisi kullanıyor |

### StatsBomb Open Data Detay
- **GitHub**: https://github.com/statsbomb/open-data
- **Format**: JSON, her event için: type, player, location (x,y), timestamp, shot outcome
- **Kapsam**: 
  - La Liga 2004-2020
  - Premier League 2003-2015  
  - World Cup 2018, 2022
  - Euro 2020
  - Kadın futbolu
  - Messi özel dataset
- **Veri içeriği**: Şut pozisyonu (x,y), şut açısı, vücut bölgesi, baskı altında mı, asist tipi...

### Uygulama Yolu
1. StatsBomb open data indir (GitHub'dan ~2GB JSON)
2. JSON parse → C# modellerine dönüştür
3. xG model eğit:
   - Feature: mesafe, açı, vücut bölgesi, savunma baskısı, asist tipi
   - Logistic regression veya XGBoost (ML.NET)
4. Yeni maçlara uygulama: Fotmob event data (varsa) veya manuel

### Zorluk seviyesi: ⭐⭐⭐⭐ (yüksek — veri işleme + model eğitimi)

---

## #42 Hibrit Bayes Ağları 🟢 UYGULANABİLİR

### Kütüphane Durumu
| Kütüphane | Durum | Açıklama |
|-----------|-------|----------|
| **Infer.NET** | ✅ Microsoft/dotnet/infer | Bayesian inference framework, C#, MIT license |
| **ML.NET** | 🟡 Kısmen | Bayesçi modeller sınırlı |
| **Kendi BN** | 🔧 Mümkün | Basit Bayes ağı ~300 satır |

### Infer.NET Detay
- **GitHub**: https://github.com/dotnet/infer (2K stars)
- **NuGet**: `dotnet add package Microsoft.ML.Probabilistic` 
- **Özellikler**: Factor graphs, Expectation Propagation, Variational Message Passing, Gibbs sampling
- **Örnek**: Wet grass/sprinkler/rain Bayes ağı
- **Football uygulaması**:
  - Node'lar: TeamStrength, Moral, Injuries, Fatigue, Weather
  - Edge'ler: causal relationships
  - Inference: P(MatchOutcome | evidence)

### pi-football Hibrit Model
- Uzman bilgisi (sakatlık, moral, yorgunluk) + istatistiksel veri
- Infer.NET ile factor graph olarak modellenebilir
- Subjektif prior'lar: "Kadro değeri", "Derbi motivasyonu", "Teknik direktör kalitesi"

### Zorluk seviyesi: ⭐⭐⭐ (Infer.NET öğrenme eğrisi var)

---

## #56 Markowitz / Black-Litterman 🟢 UYGULANABİLİR

### Kütüphane Durumu
| Kütüphane | Durum | Açıklama |
|-----------|-------|----------|
| **MathNet.Numerics** | ✅ Matrix işlemleri | LinearAlgebra, covariance matrix |
| **Kendi implementasyon** | 🔧 ~200 satır | Formül net |
| **Accord.NET** | ⚠️ Deprecated | Eskiden vardı |

### Uygulama Yolu

**Markowitz Portföy Optimizasyonu**:
```
min w^T Σ w  subject to: w^T μ ≥ target_return, Σw = 1, w ≥ 0
```
- Σ: kovaryans matrisi (sonuçlar arası korelasyon)
- μ: beklenen getiri vektörü (model probability'lerinden edge)
- w: bahis ağırlıkları (hangi maça ne kadar)
- Quadratic programming → MathNet.Numerics ile solve

**Black-Litterman**:
```
μ_BL = [(τΣ)^(-1) + P^T Ω^(-1) P]^(-1) · [(τΣ)^(-1)Π + P^T Ω^(-1) Q]
```
- Π: piyasa dengesi (implied probabilities from odds)
- Q: model görüşleri (bizim prediction'lar)
- Ω: görüş belirsizliği (model confidence)

### Zorluk seviyesi: ⭐⭐⭐ (orta — quadratic optimization bilgisi gerekli)

---

## Özet: Uygulanabilirlik Matrisi

| # | Model | Kütüphane | Veri | Efor | Önerilen Öncelik |
|---|-------|-----------|------|------|------------------|
| 10 | Weibull+Copula | MathNet.Numerics ✅ | ✅ Mevcut gol verisi | 4-6 saat | P2 |
| 11 | Dinamik Durum | MathNet.Filtering ✅ | ✅ Mevcut sonuçlar | 3-4 saat | P1 |
| 20 | GAP Rating | Yok (kendi) | 🟡 Scraper genişletme | 6-8 saat | P2 |
| 23 | xG Modelleri | ML.NET / kendi | ✅ StatsBomb Open Data | 12-16 saat | P2 |
| 42 | Hibrit Bayes | **Infer.NET** ✅ | ✅ Mevcut + uzman | 8-12 saat | P1 |
| 56 | Markowitz/BL | MathNet.Numerics ✅ | ✅ Prediction sonuçları | 4-6 saat | P1 |

### Önerilen Sıralama
1. 🥇 **Dinamik Durum (#11)** — En kolay, hemen başlanabilir
2. 🥈 **Markowitz (#56)** — Kelly Criterion'ın doğal uzantısı, portföy optimizasyonu
3. 🥉 **Hibrit Bayes (#42)** — Infer.NET ile güçlü, sakatlık/moral gibi faktörleri ekler
4. **Weibull+Copula (#10)** — Matematik ağır ama değerli
5. **GAP Rating (#20)** — Scraper önce genişlemeli
6. **xG (#23)** — En yüksek efor, StatsBomb verisi ayrı proje olabilir

---

## NuGet Paketleri (eklenmesi gerekenler)

```bash
# Mevcut projeye eklenecek:
dotnet add src/Sportoto.Prediction package MathNet.Numerics        # Weibull, Copula, Optimization
dotnet add src/Sportoto.Prediction package MathNet.Filtering        # Kalman filter
dotnet add src/Sportoto.Prediction package Microsoft.ML.Probabilistic # Infer.NET
```

## Veri İndirme (StatsBomb)
```bash
git clone https://github.com/statsbomb/open-data.git data/statsbomb
# ~2GB JSON data
```
