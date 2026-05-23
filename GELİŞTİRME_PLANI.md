# Sportoto Tahmin Sistemi — Kapsamlı Geliştirme Planı

## 1. Araştırma Bulguları

### Sportoto Oyun Yapısı
- **15 maç** listelenir, her maç için **3 sonuç**: `1` (ev sahibi), `2` (deplasman), `0` (beraberlik)
- **Sistemli oynama**: Birden fazla tahmin işaretlenebilir (2'li veya 3'lü), kolon sayısı artar
- **Misli çarpanı**: 2-9 arası rakam + ek çarpanlar
- Kupon: A/B/C/D olmak üzere **4 kolon**
- **Hafta içi** maçları için ayrı kupon
- Ödül yapısı: 15 bilen → 14 bilen → 13 bilen → 12 bilen

### Fotmob Scraping
- `robots.txt`: `/api/*` genel botlara **yasak**, Googlebot/Bingbot/Qwantbot'a **izinli**
- Mevcut araçlar:
  - **FMScraper** (Python, PyPI): Selenium tabanlı, kapsamlı maç istatistikleri
  - **worldfootballR** (R paketi): Fotmob verisi çekme desteği
  - **fotmob-scraper** (GitHub): Round/season bazlı scraping
- Strateji: Fotmob web sayfaları HTML scraping (API yerine) — API yasak ama web sayfalarına `Allow: /`
- Rate limiting ile sorumlu scraping

### Mevcut Dokümanlar (D:\sportoto\docs\)
1. **futbol-analiz-metotlari.md** — 14 olasılıksal model + 5 rating sistemi + feature mühendisliği
2. **TAHM.md** — Poisson, Dixon-Coles (ρ), zaman decay (ξ), Rue-Salvesen (γ), Bradley-Terry
3. **Shot Quality Model.md** — xG modeli, şut kalitesi değerlendirmesi
4. **Senn-William.md** — xG metriklerinin değerlendirilmesi (Bachelor tezi)
5. **144180-improving-expected-goals-xg-models.md** — XGBoost xG modeli, angular pressure

### Mevcut Araçlar (Sistem)
| Araç | Sürüm |
|------|-------|
| .NET SDK | 9.0.308 (+7.0, 8.0) |
| Python | 3.13.5 |
| Node.js | 22.14.0 |
| PostgreSQL | 17.6 |

---

## 2. Teknoloji Seçimi

| Bileşen | Seçim | Gerekçe |
|---------|-------|---------|
| **UI Framework** | WinUI 3 (Windows App SDK) | Kullanıcı tercihi, modern Fluent Design |
| **.NET Sürümü** | .NET 9 | En güncel LTS benzeri |
| **MVVM Toolkit** | CommunityToolkit.Mvvm | Source generators, ObservableObject, RelayCommand |
| **ORM / Veri** | Npgsql + Dapper (veya EF Core) | PostgreSQL bağlantısı |
| **Scraping** | Python (fmscraper + selenium) | Fotmob'dan veri çekme |
| **ML/Prediction** | Pure C# matematik kütüphanesi | Poisson, Dixon-Coles, Elo, Glicko — ML.NET opsiyonel |
| **Grafik** | LiveCharts2 / OxyPlot / SkiaSharp | Veri görselleştirme |
| **PDF** | QuestPDF | Rapor çıktısı |
| **DI** | Microsoft.Extensions.DependencyInjection | Built-in |

---

## 3. Proje Yapısı

```
D:\sportoto\
├── Sportoto.sln
├── src/
│   ├── Sportoto.App/              # WinUI 3 Desktop Uygulaması
│   │   ├── Views/                  # XAML Sayfaları
│   │   ├── ViewModels/             # MVVM ViewModelleri
│   │   ├── Controls/               # Özel kontroller
│   │   └── Converters/             # Value converters
│   │
│   ├── Sportoto.Core/             # Domain modelleri ve iş mantığı
│   │   ├── Models/                 # Match, Team, Coupon, Prediction...
│   │   ├── Services/               # PredictionService, BacktestService...
│   │   └── Interfaces/             # IScraperService, IPredictionModel...
│   │
│   ├── Sportoto.Data/             # Veri erişim katmanı
│   │   ├── Database/               # PostgreSQL bağlantısı, migrations
│   │   ├── Repositories/           # Repository pattern
│   │   └── Migrations/             # Schema migrations
│   │
│   └── Sportoto.Prediction/       # Tahmin motoru
│       ├── Models/                  # PoissonModel, DixonColesModel, EloModel...
│       ├── Features/                # Feature engineering
│       └── Validation/              # RPS, log-likelihood
│
├── scrapers/                       # Python scraping araçları
│   ├── fotmob_scraper.py
│   └── requirements.txt
│
├── scripts/                        # DB setup, backfill
│   └── init_db.sql
│
├── docs/                           # Mevcut dokümanlar
│   └── ...
└── tests/
    ├── Sportoto.Core.Tests/
    └── Sportoto.Prediction.Tests/
```

---

## 4. Aşamalı Geliştirme Planı

### 🟢 AŞAMA 1 — Altyapı ve Temel Mimari (Öncelik: En Yüksek)

| Görev | Süre | Çıktı |
|-------|------|-------|
| 1.1 | .NET workload `maui-windows` kurulumu | ~5dk | WinUI 3 şablonları hazır |
| 1.2 | WinUI 3 projesi oluşturma + çalıştırma testi | ~15dk | Boş pencere açılıyor |
| 1.3 | PostgreSQL veritabanı kurulumu (schema) | ~30dk | Tablolar: teams, matches, predictions, coupons, backtest_results |
| 1.4 | Core katmanı: domain modelleri (Match, Team, Season) | ~20dk | POCO sınıflar |
| 1.5 | Data katmanı: Repository pattern + PostgreSQL bağlantısı | ~30dk | CRUD çalışıyor |
| 1.6 | Scraper servisi: Python Fotmob scraper (listeler + sonuçlar) | ~1sa | Maç verisi çekilebiliyor |
| 1.7 | Dependency Injection kurulumu | ~15dk | Servisler DI'da |

### 🟡 AŞAMA 2 — Tahmin Motoru (Öncelik: Yüksek)

| Görev | Süre | Çıktı |
|-------|------|-------|
| 2.1 | **Poisson Modeli** (bağımsız çift Poisson) | ~1sa | Maç sonucu olasılıkları |
| 2.2 | **Dixon-Coles Modeli** (ρ düzeltmesi + time-decay ξ) | ~1.5sa | Düşük skor düzeltmeli olasılıklar |
| 2.3 | **Elo Rating Sistemi** (dinamik takım gücü) | ~45dk | Takım rating'leri |
| 2.4 | **Glicko-2 Sistemi** (belirsizlik ölçümü) | ~1sa | Rating + RD + volatilite |
| 2.5 | **Çift Değişkenli Poisson (Bivariate)** | ~1sa | Korelasyonlu gol modellemesi |
| 2.6 | **RPS doğrulama** metrikleri | ~30dk | Model karşılaştırma |
| 2.7 | **Ensemble**: modelleri birleştirme stratejisi | ~1sa | Ağırlıklı tahmin |

### 🔵 AŞAMA 3 — WinUI Desktop Uygulaması (Öncelik: Yüksek)

| Görev | Süre | Çıktı |
|-------|------|-------|
| 3.1 | Ana pencere: NavigationView + sayfa sistemi | ~1sa | Shell çalışıyor |
| 3.2 | **Maç Listesi Sayfası**: Haftanın maçları + skorlar | ~1.5sa | Güncel veri gösteriliyor |
| 3.3 | **Tahmin Sayfası**: Model seçimi → 1X2 olasılıkları | ~2sa | Kupon önerisi üretiliyor |
| 3.4 | **Kupon Oluşturucu**: Otomatik kupon + sistemli oynama | ~1.5sa | PDF çıktı |
| 3.5 | **Backtest Sayfası**: Tarih aralığı, model seçimi, sonuç | ~2sa | Backtest raporu |
| 3.6 | **Takım Analizi**: Takım profilleri, form grafikleri | ~1.5sa | Detaylı takım sayfası |
| 3.7 | **Ayarlar**: Veritabanı, scraper, model parametreleri | ~1sa | Konfigürasyon |

### 🟣 AŞAMA 4 — Backtest Sistemi (Öncelik: Yüksek)

| Görev | Süre | Çıktı |
|-------|------|-------|
| 4.1 | Backtest motoru: geçmiş maçları "oynanmamış" kabul et | ~1sa | Backtest pipeline'ı |
| 4.2 | Haftalık simülasyon: her hafta için tahmin + gerçek sonuç | ~1.5sa | Haftalık rapor |
| 4.3 | İstatistiksel metrikler: accuracy, ROI, RPS, Brier | ~1sa | Performans dashboard |
| 4.4 | Model karşılaştırma: aynı veriyle tüm modeller | ~1sa | Sıralama tablosu |
| 4.5 | **Kupon simülasyonu**: sistemli oynama stratejileri | ~1.5sa | Gerçekçi getiri |
| 4.6 | Backtest verisini scraping ile çekme (geçmiş sezonlar) | ~2sa | Tarihsel veri DB'de |

### ⚪ AŞAMA 5 — İleri Düzey Özellikler (Öncelik: Orta)

| Görev | Süre | Çıktı |
|-------|------|-------|
| 5.1 | xG Modeli (şut pozisyonu + defansif baskı) | ~2sa | xG değerleri |
| 5.2 | Oran analizi: piyasa oranlarından zımni olasılık çıkarımı | ~1sa | Over-under değerlendirme |
| 5.3 | Feature engineering: form, sakatlık, head-to-head | ~1.5sa | Zenginleştirilmiş veri |
| 5.4 | Otomatik scraping: haftalık veri çekme + tahmin üretme | ~1sa | Tam otomasyon |
| 5.5 | PDF rapor çıktısı (QuestPDF) | ~1sa | Yazdırılabilir kupon |

---

## 5. PostgreSQL Veritabanı Şeması (Taslak)

```sql
-- Takımlar
CREATE TABLE teams (
    id SERIAL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    short_name VARCHAR(10),
    country VARCHAR(50),
    league VARCHAR(50),
    created_at TIMESTAMP DEFAULT NOW()
);

-- Maçlar
CREATE TABLE matches (
    id SERIAL PRIMARY KEY,
    week INTEGER NOT NULL,
    season VARCHAR(20) NOT NULL,       -- "2025-2026"
    home_team_id INTEGER REFERENCES teams(id),
    away_team_id INTEGER REFERENCES teams(id),
    match_date TIMESTAMP,
    home_score INTEGER,                -- NULL if not played yet
    away_score INTEGER,
    result CHAR(1),                    -- '1', '2', '0' — NULL if not played
    fotmob_match_id VARCHAR(50),
    status VARCHAR(20) DEFAULT 'scheduled',  -- scheduled, played, postponed
    created_at TIMESTAMP DEFAULT NOW()
);

-- Tahmin Modelleri
CREATE TABLE prediction_models (
    id SERIAL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,        -- "Dixon-Coles", "Poisson", "Elo"
    version VARCHAR(20),
    parameters JSONB,                   -- model parametreleri
    description TEXT,
    created_at TIMESTAMP DEFAULT NOW()
);

-- Tahmin Sonuçları
CREATE TABLE predictions (
    id SERIAL PRIMARY KEY,
    match_id INTEGER REFERENCES matches(id),
    model_id INTEGER REFERENCES prediction_models(id),
    prob_home DECIMAL(5,4),            -- P(1)
    prob_draw DECIMAL(5,4),            -- P(0) 
    prob_away DECIMAL(5,4),            -- P(2)
    predicted_result CHAR(1),          -- En yüksek olasılıklı sonuç
    confidence DECIMAL(5,4),            -- Güven skoru
    home_expected_goals DECIMAL(5,3),   -- λ_home
    away_expected_goals DECIMAL(5,3),   -- λ_away
    created_at TIMESTAMP DEFAULT NOW()
);

-- Backtest Çalışmaları
CREATE TABLE backtest_runs (
    id SERIAL PRIMARY KEY,
    model_id INTEGER REFERENCES prediction_models(id),
    season VARCHAR(20) NOT NULL,
    start_week INTEGER,
    end_week INTEGER,
    parameters JSONB,
    total_matches INTEGER,
    accuracy DECIMAL(5,4),
    rps_score DECIMAL(6,5),
    roi_pct DECIMAL(7,4),
    created_at TIMESTAMP DEFAULT NOW()
);

-- Takım Rating'leri (zaman serisi)
CREATE TABLE team_ratings (
    id SERIAL PRIMARY KEY,
    team_id INTEGER REFERENCES teams(id),
    rating_system VARCHAR(20) NOT NULL, -- 'elo', 'glicko', 'bt'
    rating DECIMAL(8,3),
    rd DECIMAL(8,3),                    -- Rating Deviation (Glicko)
    volatility DECIMAL(8,5),            -- Glicko-2
    week INTEGER,
    season VARCHAR(20),
    created_at TIMESTAMP DEFAULT NOW()
);
```

---

## 6. Tahmin Modeli Stratejisi

### Çekirdek Modeller (AŞAMA 2)
```mermaid
flowchart LR
    A[Takım Hücum/Savunma Gücü] --> B[Poisson λ Hesaplama]
    B --> C{Model Seçimi}
    C --> D[Dixon-Coles: ρ düzeltme]
    C --> E[Bivariate Poisson: kovaryans]
    C --> F[Sıfır Şişirilmiş: ZIP]
    D --> G[Skor Olasılık Matrisi]
    E --> G
    F --> G
    G --> H[1X2 Olasılıkları]
    H --> I[Ensemble Ağırlıklı]
    A --> J[Rating Sistemleri]
    J --> K[Elo / Glicko-2]
    K --> L[Güç Farkı → 1X2]
    L --> I
```

### Feature Engineering Planı
- **Temel**: Gol sayıları, ev/deplasman performansı
- **Form**: Son 5 maç, gidişat eğrisi (time-decay ξ)
- **H2H**: Head-to-head geçmişi
- **Rating farkı**: Elo/Glicko farkı
- **Lig bazlı**: Her lig için ayrı parametreler
- **Mevsimsel**: Sezon içi trend

---

## 7. Scraping Stratejisi

```mermaid
flowchart LR
    A[Sportoto.gov.tr] --> B[HTML Parse: Liste + Sonuçlar]
    B --> C[(PostgreSQL)]
    D[Fotmob.com] --> E[HTML Scrape: Web Sayfaları]
    E --> F[Maç İstatistikleri]
    F --> C
    C --> G[C# Tahmin Motoru]
    G --> H[WinUI UI]
```

Fotmob için:
1. **Haftalık liste**: `https://www.fotmob.com/tr/leagues/{league_id}/matches/{season}/{week}`
2. **Maç detayı**: `https://www.fotmob.com/tr/matches/{match_id}`
3. Rate limit: 1-2 saniye aralıklı istek
4. User-Agent: Tarayıcı gibi davran

---

## 8. Çalışma Başlatma

İlk adım olarak **AŞAMA 1**'e başlayalım:

1. `dotnet workload install maui-windows` — WinUI 3 altyapısı
2. Solution + proje yapısını oluşturma
3. PostgreSQL veritabanı kurulumu
4. Domain modelleri
5. Data katmanı

Devam etmek için onayınızı bekliyorum. 🚀
