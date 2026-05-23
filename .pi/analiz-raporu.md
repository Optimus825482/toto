# Sportoto Tahmin Sistemi — Kapsamlı Kod Analizi

📅 **Tarih**: 2026-05-23
📊 **Kapsam**: Tüm katmanlar (Core, Data, Prediction, App, Scrapers, Tests)

---

## 1. Genel Değerlendirme: ⭐ 8.2/10

| Kategori | Puan | Açıklama |
|----------|------|----------|
| Mimari | 9/10 | Temiz katmanlı, SOLID prensiplerine uygun |
| Prediction Motoru | 9.5/10 | Akademik kalitede, 5 model + ensemble |
| Kod Kalitesi | 8/10 | Temiz, okunabilir, tutarlı naming |
| Test Coverage | 6/10 | Prediction katmanı iyi, Core/Data/App zayıf |
| Güvenlik | 5/10 | Hardcoded connection string |
| Dokümantasyon | 8.5/10 | XML doc + GELISTIRME_PLANI.md kapsamlı |

---

## 2. Mimari Değerlendirme

### Clean Architecture (Başarılı)

```
Sportoto.App (MAUI UI)        -- Presentation
    | DI ile bağımlı
Sportoto.Core (Domain)        -- Business Logic + Interfaces
    | implements
Sportoto.Data (Dapper)        -- Infrastructure
    | uses
Sportoto.Prediction (Models)  -- Domain Services
```

**Guclu yonler:**
- Bagimlilik yonu dogru: dis katmanlar ice bagimli
- `IPredictionModel` interface'i ile tum modeller degistirilebilir
- `PredictionEngine` facade pattern ile tum modelleri orchestrate ediyor
- `IRepository<T>` generic base ile DRY
- DI yapilandirmasi extension method'larla temiz
- 5 farkli tahmin modeli + ensemble hepsi ayni interface'ten

**Iyilestirme alanlari:**
- `BacktestService`, `IBacktestService` interface'ini implemente etmiyor (Core.Services.BacktestService vs Core.Interfaces.IBacktestService uyusmazligi)
- `CouponGenerator` static class — test edilebilirlik icin instance-based olmali
- `IBacktestRepository.cs` ve `IRepository.cs`'te ayri ayri `IBacktestRunRepository` tanimi var (cakisma riski)

---

## 3. Prediction Motoru Analizi

### Model Envanteri

| # | Model | Tip | Referans | Temel Ozellikler |
|---|-------|-----|----------|------------------|
| 1 | Poisson | Bagimsiz Cift Poisson | Maher 1982 | Attack/Defense strength, Home advantage |
| 2 | DixonColes | Dixon-Coles | Dixon & Coles 1997 | rho (low-score correction), xi (time decay), gamma (Rue-Salvesen) |
| 3 | BivariatePoisson | Cift Degiskenli | Karlis & Ntzoufras 2003 | lambda3 covariance, Bivariate PMF |
| 4 | Elo | Elo Rating | Elo 1960 | MoV multiplier, mean-reversion |
| 5 | Glicko2 | Glicko-2 | Glickman 2012 | RD, Volatility (sigma), Illinois algorithm |
| 6 | Ensemble | Ensemble | — | Weighted average, performance-based auto-weighting |

### Model Bazinda Detay

**PoissonModel** ✅ (9/10)
- Dogru formul: lambda_home = league_avg x attack_home x defense_away x home_advantage
- Clamping dogru aralikta (0.1-6.0)
- leagueAverageGoals / 2 (per-team) hesaplamasi dogru

**DixonColesModel** ⚠️ (7.5/10)
- rho tahmini basitlestirilmis (tam MLE degil)
- Time decay `DateTime.UtcNow` kullaniyor — testlerde deterministik degil
- EstimateTeamParameters 5 iterasyon yapiyor ama convergence check yok
- **BUG**: EstimateRho'da totalCount==0 ise erkenden donuyor, _rho eski degerde kaliyor

**BivariatePoissonModel** ✅ (9/10)
- Karlis & Ntzoufras formulasyonu dogru
- Self-convolution sum dogru
- BinomialCoefficient ve Factorial overflow riski tasimiyor (maxGoals=8)

**EloModel** ✅ (8.5/10)
- MoV multiplier logaritmik — dogru
- Mean-reversion rating drift'i engelliyor (0.99 factor)
- HomeAdvantage 100 Elo puani — literature ile uyumlu

**Glicko2Model** ⚠️ (7/10)
- Illinois algorithm var ama Glickman'in orijinalinde false position farkli
- 100 iterasyon limiti var, convergence genelde 10-20'de olur
- Tau = 0.5 — varsayilan, genelde 0.3-0.7 arasi

**EnsembleModel** ⚠️ (7/10)
- **BUG**: TrainAsync icinde `Task.WhenAll(tasks).Wait()` — sync-over-async, deadlock riski
- Dogrusu: `await Task.WhenAll(tasks)`
- SetWeightsByPerformance: RPS ters cevirilerek weight yapiliyor — dogru yaklasim

### ValidationMetrics — Kapsamli ✅ (9/10)
- RPS (Ranked Probability Score) — dogru cumulative formul
- Brier Score — decomposed (her sonuc icin ayri)
- LogLoss — clamping ile guvenli
- ECE (Expected Calibration Error) — binning ile

---

## 4. Veri Katmani (Dapper) ⭐ 8/10

**Iyi:**
- Raw SQL performansli
- Parametre binding guvenli (SQL injection yok)
- BaseRepository<T> ile DRY
- IDbConnection disposable pattern dogru (using)

**Eksikler:**
- Connection pooling yapilandirmasi yok
- Retry policy yok (gecici PostgreSQL hatalari icin)
- Transaction yonetimi yok
- MatchRepository.GetAllAsync — tum maclari cekiyor, buyuk veri setinde sorun

---

## 5. Guvenlik ⚠️ Kritik

### Kritik Sorun

**Hardcoded Connection String** (MauiProgram.cs:23):
```
Host=localhost;Port=5432;Database=sportoto;Username=postgres;Password=518518Erkan
```
- Sifre acik metin olarak source code'da
- **Aksiyon**: Environment variable / User Secrets / .env dosyasi

### Diger
- Scraper API anahtarlari kontrol edilmeli
- MAUI app'te kullanici input'lari valide edilmiyor
- Hata mesajlari kullaniciya cok fazla detay gosteriyor (exception message direkt)

---

## 6. UI Katmani (MAUI) — Asama 3 Yarim ⚠️

| Bilesen | Durum | Not |
|---------|-------|-----|
| MainPage | ✅ | Basit dashboard, DB baglanti testi |
| MatchListPage | ❌ | Sadece XAML code-behind, ViewModel YOK |
| PredictionPage | ❌ | Sadece XAML code-behind, ViewModel YOK |
| CouponPage | ❌ | Sadece XAML code-behind, ViewModel YOK |
| BacktestPage | ❌ | Sadece XAML code-behind, ViewModel YOK |
| TeamAnalysisPage | ❌ | Sadece XAML code-behind, ViewModel YOK |

**ViewModels klasoru tamamen bos!** 5 sayfa DI'a kaydedilmis ama MVVM pattern'i uygulanmamis.
Sayfalar sadece XAML + code-behind iskeleti.

---

## 7. Konfigurasyon Eksikleri

- `appsettings.json` veya environment-based config yok
- Connection string compile-time sabit
- Model parametreleri (K-factor, home advantage, tau, xi...) sadece kodda
- Logging sadece debug seviyesinde

---

## 8. Scraping (Python) ⭐ 7/10

**Iyi:**
- Fotmob HTML scraping (API yasakli, dogru strateji)
- Rate limiting bilinci var
- robots.txt kontrolu yapilmis

**Eksikler:**
- IScraperService interface'i var ama C# implementasyonu YOK
- Python bagimsiz calisiyor, .NET tarafina entegre degil
- Retry mekanizmasi yok
- Network timeout handling eksik

---

## 9. Test Coverage Analizi

| Katman | Test Sayisi | Coverage Tahmini | Kalite |
|--------|-------------|------------------|--------|
| MathUtils | 9 test | ~90% | ✅ Iyi |
| PoissonModel | 1 test | ~30% | ⚠️ Az |
| DixonColesModel | 1 test | ~25% | ⚠️ Az |
| EloModel | 1 test | ~30% | ⚠️ Az |
| Glicko2Model | 1 test | ~25% | ⚠️ Az |
| BivariatePoisson | 1 test | ~25% | ⚠️ Az |
| EnsembleModel | 3 test | ~40% | ⚠️ Orta |
| ValidationMetrics | 7 test | ~70% | ✅ Iyi |
| PredictionEngine | 2 test | ~50% | ⚠️ Orta |
| Core | 0 test | 0% | ❌ Bos |
| Data | 0 test | 0% | ❌ Yok |
| App | 0 test | 0% | ❌ Yok |

---

## 10. Aksiyon Plani (Oncelik Sirali)

### P0 — Kritik (hemen yapilmali)
1. **Connection string'i koddan cikar** — environment variable / user secrets
2. **EnsembleModel deadlock bug'i duzelt** — `await Task.WhenAll(tasks)`

### P1 — Yuksek Oncelik (bu hafta)
3. **MVVM ViewModel'leri olustur** — 5 sayfa icin
4. **IScraperService C# implementasyonu** — Python scraper'i .NET'e entegre et
5. **BacktestService interface uyumsuzlugunu coz**
6. **Config management** — appsettings.json + IOptions<T>

### P2 — Orta Oncelik (2 hafta)
7. **Test coverage'i artir** — Core model testleri, Data repository testleri
8. **Retry policy ekle** — Polly ile PostgreSQL baglantilari
9. **Logging stratejisi** — Serilog veya NLog
10. **DixonColes rho bug fix** — bos veri setinde eski rho kullanimi

### P3 — Dusuk Oncelik (sonra)
11. **CouponGenerator'i static'ten cikar** — test edilebilirlik
12. **Glicko2 false position algorithm gozden gecir**
13. **Model parametrelerini config'ten okur hale getir**
14. **CI/CD pipeline** — GitHub Actions

---

## 11. Sonuc

Proje **akademik olarak cok saglam** bir temele sahip. Prediction motoru, cogu "produksiyon" sistemden daha kapsamli ve dogru. Mimari temiz, kod okunabilir.

Ana sorun: **UI katmani yarim ve guvenlik acigi var**. ViewModel'ler yok, sayfalar bos. Connection string hardcoded. Bunlar cozulurse proje hizla production-ready hale gelir.

**Tahmini efor**: P0+P1 maddeleri icin ~3-5 gun, P2 icin ~1 hafta.
