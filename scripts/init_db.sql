-- Sportoto Tahmin Sistemi - Veritabani Semasi
-- PostgreSQL 17

-- Veritabanini olustur (calistir: createdb -U postgres sportoto)
-- \c sportoto

CREATE TABLE IF NOT EXISTS teams (
    id SERIAL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    short_name VARCHAR(10),
    country VARCHAR(50),
    league VARCHAR(50),
    fotmob_team_id INTEGER,
    created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS idx_teams_name ON teams(name);
CREATE INDEX IF NOT EXISTS idx_teams_fotmob_id ON teams(fotmob_team_id);

CREATE TABLE IF NOT EXISTS matches (
    id SERIAL PRIMARY KEY,
    week INTEGER NOT NULL,
    season VARCHAR(20) NOT NULL,
    list_number INTEGER DEFAULT 1,
    match_order INTEGER NOT NULL,
    home_team_id INTEGER NOT NULL REFERENCES teams(id),
    away_team_id INTEGER NOT NULL REFERENCES teams(id),
    match_date TIMESTAMP WITH TIME ZONE,
    home_score INTEGER,
    away_score INTEGER,
    result CHAR(1),
    fotmob_match_id INTEGER,
    fotmob_league_id INTEGER,
    status VARCHAR(20) DEFAULT 'scheduled',
    created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW(),
    CONSTRAINT chk_result CHECK (result IN ('1', '2', '0')),
    CONSTRAINT chk_status CHECK (status IN ('scheduled', 'played', 'postponed', 'cancelled'))
);

CREATE INDEX IF NOT EXISTS idx_matches_week ON matches(week, season);
CREATE INDEX IF NOT EXISTS idx_matches_season ON matches(season);
CREATE INDEX IF NOT EXISTS idx_matches_fotmob_id ON matches(fotmob_match_id);
CREATE INDEX IF NOT EXISTS idx_matches_team ON matches(home_team_id);
CREATE INDEX IF NOT EXISTS idx_matches_status ON matches(status);

CREATE TABLE IF NOT EXISTS prediction_models (
    id SERIAL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    version VARCHAR(20) DEFAULT '1.0',
    parameters JSONB,
    description TEXT,
    model_type VARCHAR(30) NOT NULL,
    created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_prediction_models_type ON prediction_models(model_type);

CREATE TABLE IF NOT EXISTS predictions (
    id SERIAL PRIMARY KEY,
    match_id INTEGER NOT NULL REFERENCES matches(id) ON DELETE CASCADE,
    model_id INTEGER NOT NULL REFERENCES prediction_models(id) ON DELETE CASCADE,
    prob_home DECIMAL(5,4) NOT NULL,
    prob_draw DECIMAL(5,4) NOT NULL,
    prob_away DECIMAL(5,4) NOT NULL,
    predicted_result CHAR(1) NOT NULL,
    confidence DECIMAL(5,4),
    home_expected_goals DECIMAL(5,3),
    away_expected_goals DECIMAL(5,3),
    was_correct BOOLEAN,
    prob_over25 DECIMAL(5,4),
    prob_under25 DECIMAL(5,4),
    prob_btts DECIMAL(5,4),
    score_matrix JSONB,
    created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW(),
    CONSTRAINT chk_pred_result CHECK (predicted_result IN ('1', '2', '0'))
);

CREATE INDEX IF NOT EXISTS idx_predictions_match ON predictions(match_id);
CREATE INDEX IF NOT EXISTS idx_predictions_model ON predictions(model_id);
CREATE INDEX IF NOT EXISTS idx_predictions_week ON predictions(match_id, model_id);

CREATE TABLE IF NOT EXISTS backtest_runs (
    id SERIAL PRIMARY KEY,
    model_id INTEGER NOT NULL REFERENCES prediction_models(id) ON DELETE CASCADE,
    season VARCHAR(20) NOT NULL,
    start_week INTEGER NOT NULL,
    end_week INTEGER NOT NULL,
    parameters JSONB,
    total_matches INTEGER DEFAULT 0,
    accuracy DECIMAL(5,4),
    rps_score DECIMAL(6,5),
    brier_score DECIMAL(6,5),
    roi_percent DECIMAL(7,4),
    log_loss DECIMAL(8,5),
    calibration_error DECIMAL(6,5),
    duration_seconds DOUBLE PRECISION,
    created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_backtest_model ON backtest_runs(model_id);
CREATE INDEX IF NOT EXISTS idx_backtest_season ON backtest_runs(season);

CREATE TABLE IF NOT EXISTS team_ratings (
    id SERIAL PRIMARY KEY,
    team_id INTEGER NOT NULL REFERENCES teams(id) ON DELETE CASCADE,
    rating_system VARCHAR(20) NOT NULL,
    rating DECIMAL(10,3) NOT NULL,
    rd DECIMAL(10,3),
    volatility DECIMAL(10,6),
    week INTEGER NOT NULL,
    season VARCHAR(20) NOT NULL,
    created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_ratings_team ON team_ratings(team_id, rating_system);
CREATE INDEX IF NOT EXISTS idx_ratings_week ON team_ratings(week, season);

-- Seed: Varsayilan tahmin modelleri
INSERT INTO prediction_models (name, version, model_type, description) VALUES
    ('Bağımsız Poisson', '1.0', 'Poisson', 'Klasik çift Poisson modeli - takimlarin hucum/savunma gucune gore gol beklenisi'),
    ('Dixon-Coles', '1.0', 'DixonColes', 'Dusuk skor duzeltmeli Poisson modeli (rho parametresi + zaman decay)'),
    ('Elo Rating', '1.0', 'Elo', 'Dinamik Elo derecelendirme sistemine dayali tahmin'),
    ('Glicko-2', '1.0', 'Glicko', 'Belirsizlik olcumlu Glicko-2 derecelendirme sistemi'),
    ('Çift Değişkenli Poisson', '1.0', 'Bivariate', 'Korelasyonlu gol modellemesi (kovaryans)'),
    ('Ensemble', '1.0', 'Ensemble', 'Tum modellerin agirlikli bilesik tahmini')
ON CONFLICT DO NOTHING;
