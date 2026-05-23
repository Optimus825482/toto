# Sportoto Model Entegrasyon Yol Haritası

📅 Başlangıç: 2026-05-23 | 📅 Son Güncelleme: 2026-05-23
📋 Kaynak: docs/futbol-analiz-metotlari.md
🎯 Hedef: 43 modelden uygun olan 14'ünü sisteme ekle + 6 model için veri araştırması
📊 İlerleme: 14/14 model ✅ | 0/6 araştırma ⬜

---

## Durum Göstergeleri
- ⬜ Beklemede
- 🟡 Devam Ediyor
- ✅ Tamamlandı
- ❌ Engelli

---

## FAZ-1: Hemen Eklenebilir (7 model) ✅ TAMAM

| # | Model | Durum | Dosya | Test |
|---|-------|-------|-------|------|
| 5 | ZIP (Sıfır Şişirilmiş Poisson) | ✅ | ZeroInflatedPoissonModel.cs | ⬜ |
| 7 | Negatif Binom | ✅ | NegativeBinomialModel.cs | ⬜ |
| 8 | Skellam Dağılımı | ✅ | SkellamModel.cs | ⬜ |
| 21 | Bradley-Terry-Davidson | ✅ | BradleyTerryDavidsonModel.cs | ⬜ |
| 22 | PageRank Rating | ✅ | PageRankModel.cs | ⬜ |
| 31 | Veto Modeli | ✅ | VetoModel.cs | ⬜ |
| 53 | Kelly Kriteri + Fraksiyonel | ✅ | KellyCriterion.cs | ⬜ |

## FAZ-2: Orta Efor (7 model) ✅ TAMAM

| # | Model | Durum | Dosya | Test |
|---|-------|-------|-------|------|
| 6 | DIBP (Diagonal Inflated BP) | ✅ | DiagonalInflatedBivariatePoissonModel.cs | ⬜ |
| 9 | ZISM (Zero-Inflated Skellam) | ✅ | ZeroInflatedSkellamModel.cs | ⬜ |
| 17 | TrueSkill / TrueSkill 2 | ✅ | TrueSkillModel.cs | ⬜ |
| 18 | Pi-Ratings | ✅ | PiRatingsModel.cs | ⬜ |
| 19 | Berrar Rating | ✅ | BerrarRatingModel.cs | ⬜ |
| 33 | Monte Carlo Simülasyon | ✅ | MonteCarloSimulation.cs | ⬜ |
| 61 | Lojistik Regresyon | ✅ | LogisticRegressionModel.cs | ⬜ |

## FAZ-3: Veri Araştırması (PAS modeller için) 🟡

| # | Model | Durum | Araştırma Konusu |
|---|-------|-------|-----------------|
| 10 | Weibull + Frank's Copula | ⬜ | Implementasyon kütüphanesi, C# port |
| 11 | Dinamik Durum Modelleri | ⬜ | Kalman filter C# kütüphanesi |
| 20 | GAP Rating | ⬜ | Fotmob'dan şut/korner/pas verisi çekme |
| 23 | xG Modelleri | ⬜ | Event data API'leri (Opta, StatsBomb, Wyscout) |
| 42 | Hibrit Bayes Ağları | ⬜ | Infer.NET / Bayes ağ framework'leri |
| 56 | Markowitz / Black-Litterman | ⬜ | Portföy optimizasyon matematiği, C# port |

## FAZ-4: Entegrasyon & Validasyon 🟡

| Görev | Durum |
|-------|-------|
| DI kayıtları (DependencyInjection.cs) | ✅ |
| Ensemble'a otomatik dahil etme | ✅ (DI üzerinden otomatik) |
| Build kontrolü | ⬜ |
| Backtest tüm modellerle çalıştırma | ⬜ |
| RPS/Brier/LogLoss karşılaştırması | ⬜ |
| Dokümantasyon güncelleme | ⬜ |

---

## Tamamlanan Dosyalar (14 yeni + 1 güncelleme)

```
src/Sportoto.Prediction/Models/
├── ZeroInflatedPoissonModel.cs          ✅  #5  ZIP
├── NegativeBinomialModel.cs             ✅  #7  NegBinom
├── SkellamModel.cs                      ✅  #8  Skellam
├── BradleyTerryDavidsonModel.cs         ✅  #21 Bradley-Terry
├── VetoModel.cs                         ✅  #31 Veto
├── PageRankModel.cs                     ✅  #22 PageRank
├── KellyCriterion.cs                    ✅  #53 Kelly
├── DiagonalInflatedBivariatePoissonModel.cs ✅ #6 DIBP
├── ZeroInflatedSkellamModel.cs          ✅  #9  ZISM
├── TrueSkillModel.cs                    ✅  #17 TrueSkill
├── PiRatingsModel.cs                    ✅  #18 Pi-Ratings
├── BerrarRatingModel.cs                 ✅  #19 Berrar
├── MonteCarloSimulation.cs              ✅  #33 Monte Carlo
├── LogisticRegressionModel.cs           ✅  #61 Lojistik Reg.
└── DependencyInjection.cs               🔄 (güncellendi)
```

---

## Sonraki Adımlar (Erkan onayıyla)

1. **Build test**: `dotnet build src/Sportoto.Prediction` ile syntax kontrolü
2. **Faz-3 araştırma**: PAS modeller için veri/kütüphane araştırması
3. **Testler**: Her modele temel unit test
4. **Backtest**: Tüm 14 model + 6 mevcut = 20 model karşılaştırması
