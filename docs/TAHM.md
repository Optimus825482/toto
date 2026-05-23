# Futbol tahmin ve bahis modeli — birleşik notlar (TAHM + ARAŞT)

Poisson tabanlı skor modelleri, Dixon–Coles (ρ), zaman ağırlığı (ξ), Rue–Salvesen (γ), ikili sıralama (Bradley–Terry / Davidson), oranlardan çıkarım, RPS doğrulama ve R ekosistemi. `TAHM` ile `ARAST` içerikleri tek akışta birleştirildi; DC ile ξ ayrımı ve BTTS örneği düzeltildi.

---

## 1. Temel sayım dağılımları ve Poisson

Futbol tahmininde çıkış noktası, golleri **Poisson** süreci gibi modellemektir (belirli sürede nadir olay sayısı).

- **λ (lambda):** Beklenen gol; Poisson’da ortalama ve varyans bu parametreyle bağlanır. Gerçek veride **varyans = ortalama** sık ihlal edilir.
- **İki takım:** `expg1`, `expg2` ile skor olasılık matrisi.

**Bağımsızlık:** Klasik çift Poisson’da iki takımın golleri bağımsızdır. Pratikte zayıf ama anlamlı bağımlılık vardır; çarpımsal matriste **düşük skor** (0-0, 1-1) ve beraberlik hücreleri sistematik zayıf kalır → **Dixon–Coles** vb. düzeltmeler gerekir.

**Dağılım seçimi (özet):**

| Model | Rol |
|--------|-----|
| **Poisson** | Basit, hızlı; aşırı değişkenlikte zorlanabilir. |
| **Negatif binom** | **Overdispersion** (varyans > ortalama); heterojen gol eğilimleri. |
| **COMP** | Hem aşırı hem **underdispersion**; EPL gibi setlerde Poisson’dan iyi uyum raporlanabilir; **genellenebilirlik** tartışmalı olabilir. Başarı, ν’nun 1’den (Poisson) uzaklaşmasıyla ilişkilendirilir. |

**Bivariate Poisson (BP):** Karlis & Ntzoufras çizgisinde, iki takımın golleri **ortak gizil bileşen** üzerinden korelasyonlu modellenir; taktiksel etkileşimi doğrudan taşır. DC’den farklı bir model ailesidir (birçok uygulama paketi BP’yi ayrı fit eder).

---

## 2. Dixon–Coles (ρ) — düşük skor düzeltmesi

**Dixon & Coles (1997):** Bağımsız Poisson’un 0-0, 1-0, 0-1, 1-1 hücrelerindeki sapmasını **ρ** ile çarpansal düzeltir; matris **yeniden normalize** edilir.

- Örnek benchmark: bazı EPL çalışmalarında **ρ ≈ −0.13**. İşaret, veri ve parametrizasyona göre değişir; üretimde lig/sezon ile tahmin edilmelidir.

| Özellik | Bağımsız Poisson | Dixon–Coles |
|--------|-------------------|-------------|
| Düşük skor | Çarpımla sabit | ρ ile dört hücre düzeltmesi + normalizasyon |
| Korelasyon | 0 | Düşük skorda etkin bağımlılık |
| BTTS (örnek) | Daha yüksek sapma | Frekansa daha yakın olabilir |

**BTTS notu:** Karşılıklı gol olasılığı skor matrisinden türetilir. DC **yalnızca** “p11’i (1−ρ) ile çarpıp bağımsız BTTS’e eklemek” değildir; dört hücre tutarlı güncellenir ve toplam olasılık 1 kalır. Üretimde `goalmodel` gibi paketlerin `predict_btts` / `pbtts` yolunu kullanmak güvenlidir.

```r
# Örnek: bağımsız çift Poisson ile P(BTTS) — DC DEĞİL (karşılaştırma için)
expg1 <- 1.5; expg2 <- 1.2
prob_btts_independent <- (1 - dpois(0, expg1)) * (1 - dpois(0, expg2))
# Tam Dixon–Coles: rho + 4 hücre + normalize — goalmodel::predict_btts vb.
```

---

## 3. Zaman ağırlığı (ξ) — DC ile karıştırılmamalı

**ξ (xi)** ile maçlara üstel **decay** vermek, tipik olarak **Rue & Salvesen (2001)** ve dinamik rating / hiyerarşik Bayes çalışmalarıyla ilişkilidir; **orijinal Dixon–Coles makalesinin çekirdeği ρ düzeltmesidir**. Pratikte ikisi sık birlikte kullanılır ama **kavramsal olarak ayrı** tutulmalıdır.

Referans örnekleri (backtest; lig/sezona göre yeniden kalibre edin):

- **EPL:** ξ ≈ 0.0021  
- **Bundesliga:** ξ ≈ 0.0015  

Düşük ξ, eski maçların etkisini kısar; RPS üzerinde iyileşme rapor edilebilir.

---

## 4. Rakibi hafife alma: γ (gamma)

Rue & Salvesen tarzı modellerde güç farkına bağlı **damping** için **γ** ve örn. Δ_AB kullanılır.

Δ_AB = (attack_A + defense_A − attack_B − defense_B) / 2  

Savunma “yüksek = iyi” tanımıyla örnek: λ_A ≈ α + β + attack_A − defense_B − γ·Δ_AB.

| Lig | γ (referans) | Not |
|-----|----------------|-----|
| Premier League | ~0.10 | Daha homojen güç; sezona göre sıfıra yaklaşabilir. |
| Bundesliga | ~0.25 (0.15–0.3 aralığı raporlanabilir) | Küçümseme / direnç etkisi görece daha baskın. |

**Tanımlanabilirlik:** Bazı çalışmalarda γ’nin ML ile diğer parametrelerle birlikte kestirimi zorlaşır; **önsel sabit** veya **tahmin aşaması dış çarpan** tercih edilebilir. Alternatif olarak hiyerarşik önsel ile birlikte tahmin de yapılabilir — tek “mutlak kural” yoktur.

---

## 5. Güç sıralaması: Bradley–Terry ve Davidson (ν)

Gol yerine **ikili karşılaştırma** ile sıralama:

- **Bradley–Terry:** P(i j’yi yenir) = r_i / (r_i + r_j), r > 0.
- **Davidson:** Beraberlikler için **ν**; ν = 0 → klasik BT.

Branş örneği: hentbol ν ≈ 0.15; futbol ν ≈ 0.85 (yüksek beraberlik).

**Bayes önsel:** Dirichlet veya Normal (ör. μ, σ ile soft centering) ile aşırı uç rating’ler kısıtlanabilir. Posterior aralıkları veri seyrekliğinde genişler → risk yönetiminde “bahis almama” sinyali.

---

## 6. Bayesçi hiyerarşik ve dinamik parametreler

**Rue & Salvesen (2001)** dinamik hücum/savunma ve zaman ağırlığı çizgisini güçlendirir. **Gianluca Baio** futbol için ilgili Bayes / hierarchical literatürün parçasıdır; tek ortak “tek makale” gibi değil, **aynı ekosistem**.

Atak/defans sabit değildir; hiyerarşide **bilgi ödünç alma** ve **MCMC** (ör. **Stan**) ile güncelleme yaygındır.

---

## 7. Bahis oranlarından çıkarım

Piyasa, “kalabalığın bilgeliği” sentezi olarak kullanılabilir; ham oran = zımni olasılık değildir (**overround**).

- **Temizleme:** **Power**, **Shin** (içeriden bilgi asimetrisi varsayımı; at yarışından adapte).
- **1X2’den rating:** Marj temizliği sonrası ters problem.
- **O/U 2.5 → λ_total:** İki takımın golleri **bağımsız Poisson** ise toplam ~ **Poisson(λ₁+λ₂)**, λ_total = λ₁+λ₂. P(T ≤ 2) = `ppois(2, lambda_total)`. `implied` ile marjdan arındırılmış P(alt 2.5) bulunup **uniroot** ile λ_total eşitlenir.

---

## 8. Doğrulama: RPS ve log-olasılık

- **RPS:** 1X2 olasılık vektörünün gerçek sonuçla uyumu (0 iyi, 1 kötü uç). DC bazı **validation** setlerinde güçlü; kısa **tuning** penceresinde zayıf görünebilir → aşırı optimizasyondan kaçının.
- **Log-olasılık / tam skor:** Exact score hassasiyeti; bazı çalışmalarda **Poisson** tam skor log-prob tarafında **daha sağlam** kalırken DC/COMP RPS’de öne geçebilir.

| Model | EPL RPS (özet) | Bundesliga RPS (özet) | Skor log-prob (özet) |
|--------|----------------|------------------------|----------------------|
| Poisson | Orta | Orta | Yüksek |
| Dixon–Coles | Yüksek | Genelde güçlü | Düşük–orta |
| COMP | Yüksek | Çalışmaya göre değişir | Orta |

*Tablo nitel özet; lig, dönem ve metriğe göre değişir.*

---

## 9. R araçları ve hibrit pipeline

| Paket / araç | Kullanım |
|----------------|----------|
| **goalmodel** | Poisson, DC, negatif binom fit; **BP desteklemez**. `predict_btts` / `pbtts` DC ile uyumlu olabilir. |
| **implied** | Shin, Power vb. marj temizliği. |
| **odds.converter** | Oran formatları arası dönüşüm. |
| **Stan** | BT / Davidson Bayes çıkarımı, MCMC. |

İstatistiksel model çıktıları (olasılıklar, λ, edge) sıkça **XGBoost / LightGBM** gibi modellere **feature** olarak verilerek nihai kalite artırılır.

---

## 10. Sonuç

- **Hibrit:** DC (ρ) + zaman ağırlığı (ξ) + lig bazlı γ; gerekirse COMP/BP veya skor modeli + BT hattı.
- **Tutarlılık:** Savunma işareti ve rating tanımı uçtan uca aynı olmalı.
- **Doğrulama:** Uzun dönem RPS; parametreleri kısa örnekleme ile kilitlemeyin. Piyasa implied ile model λ/xG sapması edge analizinde kullanılabilir.

---

## Kaynak hatları (arama için)

- Dixon & Coles (1997) — ρ, düşük skor.  
- Rue & Salvesen (2001) — dinamik güç, γ, zaman ağırlığı çizgisi.  
- Karlis & Ntzoufras — bivariate Poisson.  
- Shin, Power — oranlardan olasılık.

*Sayısal örnekler (ρ, ξ, γ, ν, RPS) iç backtest veya makaleye göre değişir; üretimde lig/sezon bazlı yeniden tahmin önerilir.*

---

## 11. Expected Value (EV) Framework + Kelly Criterion

**Amaç:** Accuracy yerine profitability odaklı karar verme. Model edge'ini quantize etmek.

**EV Hesabı:**

```
EV = (model_prob × decimal_odds) - 1
```

- EV > 0 → value var (model piyasanın önünde)
- EV < 0 → value yok (PAS candidate)

**Kelly Criterion:**

```
f* = (b·p - q) / b
b = odds - 1, p = model_prob, q = 1 - p
```

- Full Kelly çok agresif → **Fractional Kelly (k=0.3)** kullanılır
- Max stake cap: bankroll'un %10'u
- Portfolio cap: toplam bankroll'un %25'i

**Value Sınıflandırması:**

| Sınıf | EV | Edge | Aksiyon |
|-------|-----|------|---------|
| STRONG_VALUE | >8% | >6% | Güçlü bahis |
| VALUE | >2% | >2% | Oynanabilir |
| FAIR | ±2% | ~0% | Pas |
| NEGATIVE | <-2% | <0% | Pas |
| AVOID | <-5% | <-3% | Kesin pas |

**Dosya:** `src/lib/ev-kelly-framework.ts`

---

## 12. Closing Line Value (CLV) Tracking

**Amaç:** Model oranları ile maç başlangıç (closing) oranlarını karşılaştırarak hangi modellerin "sharp" olduğunu tespit etmek.

**CLV Hesabı:**

```
CLV = (closing_odds / model_odds) - 1
```

- CLV > 0 → model closing'den düşük oran tahmin etmiş (sharp)
- CLV < 0 → model closing'den yüksek oran tahmin etmiş (lagging)

**CLV → Güven Boost:**

- CLV > %5 → +10 puan güven
- CLV %2-5 → +3-7 puan güven
- CLV negatif → -3 ila -7 puan güven düşüşü

**CLV → Model Ağırlığı:**

- avgCLV > %3 → ağırlık ×1.2
- avgCLV < -%3 → ağırlık ×0.7

**DB Modeli:** `ClosingLineValue` (Prisma schema'da mevcut)

**Dosya:** `src/lib/clv-tracking.ts`

---

## 13. Temporal Ensemble — Dinamik Model Ağırlıkları

**Amaç:** Her modelin son N gün içindeki performansına göre ağırlıklarını dinamik ayarlamak.

**Pencereler:**

- 7 gün: ağırlık 0.5 (en önemli)
- 14 gün: ağırlık 0.3
- 30 gün: ağırlık 0.2

**Momentum:**

- momentum = accuracy_7d - accuracy_30d
- > +5pp → "improving" → ağırlık artışı
- < -5pp → "declining" → ağırlık düşüşü
- arada → "stable"

**Regime Detection:**

- Son 7 gün gol ortalaması > 3.0 → HIGH_SCORING → ofansif modeller boost
- Son 7 gün gol ortalaması < 2.0 → LOW_SCORING → defansif modeller boost

**Blending:**

```
finalWeight = staticWeight × (1-α) + temporalWeight × α
α = 0.4 (temporal'ın payı)
```

**Dosya:** `src/lib/temporal-ensemble-weights.ts`

---

## 14. Conformal Prediction — Dağılımdan Bağımsız Güven Aralıkları

**Amaç:** Her tahmin için istatistiksel garanti ile coverage sağlayan aralıklar üretmek.

**Nonconformity Score:**

```
score = 1 - p(actual_class)
```

Düşük score = conform (uyumlu), yüksek score = nonconform (aykırı)

**Prediction Set:**

- Belirli bir confidence level (default 90%) ile olası sınıfların seti
- Set 1 eleman → model emin
- Set 2+ eleman → belirsiz
- Set 3 → çok belirsiz → PAS

**PAS Sinyali:**

- Aralık genişliği > %35 → PAS
- Prediction set > 2 sınıf → PAS

**Kalibrasyon:** Minimum 30 sample gerektirir, altında fallback aralıkları kullanır.

**Dosya:** `src/lib/conformal-prediction.ts`

---

## 15. Dirichlet Kalibrasyon — Simplex Constraint

**Amaç:** P(home) + P(draw) + P(away) = 1 kısıtını kalibrasyonda korumak.

**Platt Scaling problemi:** Her sınıfı bağımsız kalibre eder → toplam ≠ 1 olabilir.

**Dirichlet Yaklaşımları:**

1. **Temperature Scaling:** En basit. Tek parametre (T).
   - logits / T → softmax → toplam = 1 garantili
   - Overconfidence'ı düzeltir

2. **Matrix Scaling:** 3×3 matris (W) + 3 bias
   - W × logits + bias → softmax
   - Sınıflar arası ilişkiyi modelleyebilir

**Kullanım:**

```
1. CalibrationPoint3D[] topla (rawProbs + actual label)
2. trainDirichletCalibration() → params (W, bias, T)
3. applyDirichletCalibration(rawProbs, params) → calibratedProbs
```

**ECE (Expected Calibration Error) bazlı değerlendirme:**

- Kalibrasyon öncesi ve sonrası ECE karşılaştırılır
- log-loss iyileşmesi ölçülür

**Dosya:** `src/lib/dirichlet-calibration.ts`
