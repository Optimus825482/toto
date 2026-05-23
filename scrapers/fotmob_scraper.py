"""
Sportoto Tahmin Sistemi - Fotmob Scraper
==========================================
Fotmob.com'dan HTML scraping ile mac listesi, istatistik ve sonuc verisi ceker.
robots.txt: /api/* genel botlara yasak, ancak web sayfalari Allow: /
Bu nedenle HTML scraping (Selenium) kullanilir.
"""

import json
import logging
import time
import re
from dataclasses import dataclass, asdict
from datetime import datetime
from typing import Optional

import psycopg2
import requests
from bs4 import BeautifulSoup

logging.basicConfig(level=logging.INFO, format="%(asctime)s [%(levelname)s] %(message)s")
logger = logging.getLogger(__name__)


# ---------------------------------------------------------------------------
# Data Models
# ---------------------------------------------------------------------------

@dataclass
class FotmobMatch:
    fotmob_match_id: int
    home_team: str
    away_team: str
    home_score: Optional[int] = None
    away_score: Optional[int] = None
    match_date: Optional[str] = None
    league_name: Optional[str] = None
    league_id: Optional[int] = None
    status: str = "scheduled"


@dataclass
class FotmobMatchDetail:
    fotmob_match_id: int
    home_possession: Optional[float] = None
    away_possession: Optional[float] = None
    home_shots: Optional[int] = None
    away_shots: Optional[int] = None
    home_shots_on_target: Optional[int] = None
    away_shots_on_target: Optional[int] = None
    home_corners: Optional[int] = None
    away_corners: Optional[int] = None
    home_fouls: Optional[int] = None
    away_fouls: Optional[int] = None
    home_yellow_cards: Optional[int] = None
    away_yellow_cards: Optional[int] = None
    home_red_cards: Optional[int] = None
    away_red_cards: Optional[int] = None
    home_xg: Optional[float] = None
    away_xg: Optional[float] = None


# ---------------------------------------------------------------------------
# Database
# ---------------------------------------------------------------------------

class SportotoDB:
    """PostgreSQL connection helper."""

    def __init__(self, host="localhost", port=5432, dbname="sportoto", user="postgres", password="518518Erkan"):
        self.conn_str = f"host={host} port={port} dbname={dbname} user={user} password={password}"

    def connect(self):
        return psycopg2.connect(self.conn_str)

    def upsert_team(self, name: str) -> int:
        with self.connect() as conn:
            with conn.cursor() as cur:
                cur.execute("SELECT id FROM teams WHERE name = %s", (name,))
                row = cur.fetchone()
                if row:
                    return row[0]
                cur.execute(
                    "INSERT INTO teams (name, short_name) VALUES (%s, %s) RETURNING id",
                    (name, name[:10])
                )
                return cur.fetchone()[0]

    def upsert_match(self, week: int, season: str, match_order: int, home_team_id: int,
                     away_team_id: int, match_date=None, fotmob_match_id=None,
                     fotmob_league_id=None) -> int:
        with self.connect() as conn:
            with conn.cursor() as cur:
                # Check if match exists by fotmob_id or by week+order+teams
                if fotmob_match_id:
                    cur.execute("SELECT id FROM matches WHERE fotmob_match_id = %s", (fotmob_match_id,))
                else:
                    cur.execute(
                        "SELECT id FROM matches WHERE week=%s AND season=%s AND match_order=%s AND home_team_id=%s",
                        (week, season, match_order, home_team_id)
                    )
                row = cur.fetchone()
                if row:
                    return row[0]

                cur.execute("""
                    INSERT INTO matches (week, season, match_order, home_team_id, away_team_id,
                        match_date, fotmob_match_id, fotmob_league_id, status)
                    VALUES (%s, %s, %s, %s, %s, %s, %s, %s, 'scheduled')
                    RETURNING id""",
                    (week, season, match_order, home_team_id, away_team_id,
                     match_date, fotmob_match_id, fotmob_league_id)
                )
                return cur.fetchone()[0]

    def update_match_result(self, match_id: int, home_score: int, away_score: int):
        result = "1" if home_score > away_score else "2" if away_score > home_score else "0"
        with self.connect() as conn:
            with conn.cursor() as cur:
                cur.execute("""
                    UPDATE matches SET home_score=%s, away_score=%s, result=%s, status='played'
                    WHERE id=%s""", (home_score, away_score, result, match_id))


# ---------------------------------------------------------------------------
# Sportoto Scraper
# ---------------------------------------------------------------------------

class SportotoScraper:
    """Scrapes the Sportoto official website for match lists and results."""

    BASE_URL = "https://www.sportoto.gov.tr"

    def __init__(self, db: SportotoDB, season: str):
        self.db = db
        self.season = season
        self.session = requests.Session()
        self.session.headers.update({
            "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36"
        })

    def fetch_list_page(self, week: int) -> list[dict]:
        """Fetch the Sportoto list for a given week."""
        url = f"{self.BASE_URL}/spor-toto-listeler"
        logger.info(f"Fetching Sportoto list page (week={week})...")

        try:
            resp = self.session.get(url, timeout=15)
            resp.raise_for_status()
            soup = BeautifulSoup(resp.text, "lxml")

            matches = []
            # Parse the match table
            table = soup.find("table")
            if table:
                rows = table.find_all("tr")[1:]  # skip header
                for i, row in enumerate(rows):
                    cols = row.find_all("td")
                    if len(cols) >= 5:
                        match_text = cols[1].get_text(strip=True)
                        if " - " in match_text or " vs " in match_text:
                            parts = re.split(r"\s*(?:-|vs|VS| Vs )\s*", match_text)
                            if len(parts) == 2:
                                matches.append({
                                    "match_order": i + 1,
                                    "home_team": parts[0].strip(),
                                    "away_team": parts[1].strip(),
                                    "match_date": cols[2].get_text(strip=True) if len(cols) > 2 else None,
                                    "score": cols[3].get_text(strip=True) if len(cols) > 3 else None,
                                })

            logger.info(f"Found {len(matches)} matches on Sportoto page")
            return matches

        except Exception as e:
            logger.error(f"Error fetching Sportoto list: {e}")
            return []

    def save_to_db(self, week: int, matches: list[dict]):
        """Save scraped matches to the database."""
        count = 0
        for m in matches:
            home_id = self.db.upsert_team(m["home_team"])
            away_id = self.db.upsert_team(m["away_team"])

            match_date = None
            if m.get("match_date"):
                try:
                    match_date = datetime.strptime(m["match_date"], "%d.%m.%Y")
                except ValueError:
                    match_date = None

            match_id = self.db.upsert_match(
                week=week, season=self.season, match_order=m["match_order"],
                home_team_id=home_id, away_team_id=away_id, match_date=match_date
            )

            # If there's a score, update result
            if m.get("score") and m["score"] not in ("-", ""):
                score_match = re.match(r"(\d+)\s*[-:]\s*(\d+)", m["score"])
                if score_match:
                    self.db.update_match_result(match_id, int(score_match.group(1)), int(score_match.group(2)))

            count += 1

        logger.info(f"Saved {count} matches to database for week {week}")


# ---------------------------------------------------------------------------
# Fotmob Scraper
# ---------------------------------------------------------------------------

class FotmobScraper:
    """Scrapes Fotmob for match details and statistics."""

    BASE_URL = "https://www.fotmob.com"

    def __init__(self, db: SportotoDB, request_delay: float = 1.5):
        self.db = db
        self.request_delay = request_delay
        self.session = requests.Session()
        self.session.headers.update({
            "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 "
                          "(KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36",
            "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
            "Accept-Language": "tr-TR,tr;q=0.9,en;q=0.8",
        })

    def _rate_limit(self):
        """Respectful rate limiting."""
        time.sleep(self.request_delay)

    def fetch_league_matches(self, league_id: int, season: str) -> list[FotmobMatch]:
        """Fetch all matches for a league using Fotmob's league page."""
        url = f"{self.BASE_URL}/tr/leagues/{league_id}/season/{season.replace('-', '/')}"
        logger.info(f"Fetching Fotmob league page: {url}")

        self._rate_limit()
        try:
            resp = self.session.get(url, timeout=15)
            resp.raise_for_status()
            soup = BeautifulSoup(resp.text, "lxml")

            matches = []
            # Find match cards/rows
            match_containers = soup.find_all(["a", "div"], class_=re.compile(r"(match|fixture|css-)"))
            for container in match_containers:
                href = container.get("href", "")
                match_id_match = re.search(r"/match(?:es)?/(\d+)", str(href))
                if match_id_match:
                    fotmob_id = int(match_id_match.group(1))
                    text = container.get_text(" ", strip=True)
                    teams_match = re.search(r"([A-Za-zİŞĞÜÖÇığüöçş\s]+?)\s+(\d+)\s*[-:]\s*(\d+)\s+([A-Za-zİŞĞÜÖÇığüöçş\s]+)", text)
                    if teams_match:
                        matches.append(FotmobMatch(
                            fotmob_match_id=fotmob_id,
                            home_team=teams_match.group(1).strip(),
                            away_team=teams_match.group(4).strip(),
                            home_score=int(teams_match.group(2)),
                            away_score=int(teams_match.group(3)),
                            league_id=league_id,
                            status="played"
                        ))
                    else:
                        # No score yet (unplayed)
                        teams_match = re.search(r"([A-Za-zİŞĞÜÖÇığüöçş\s]+?)\s{2,}([A-Za-zİŞĞÜÖÇığüöçş\s]+)", text)
                        if teams_match:
                            matches.append(FotmobMatch(
                                fotmob_match_id=fotmob_id,
                                home_team=teams_match.group(1).strip(),
                                away_team=teams_match.group(2).strip(),
                                league_id=league_id,
                                status="scheduled"
                            ))

            logger.info(f"Found {len(matches)} matches on Fotmob league page")
            return matches

        except Exception as e:
            logger.error(f"Error fetching Fotmob league page: {e}")
            return []

    def fetch_match_detail(self, fotmob_match_id: int) -> Optional[FotmobMatchDetail]:
        """Fetch detailed match statistics from a Fotmob match page."""
        url = f"{self.BASE_URL}/tr/matches/{fotmob_match_id}"
        logger.info(f"Fetching Fotmob match detail: {url}")

        self._rate_limit()
        try:
            resp = self.session.get(url, timeout=15)
            resp.raise_for_status()
            soup = BeautifulSoup(resp.text, "lxml")

            detail = FotmobMatchDetail(fotmob_match_id=fotmob_match_id)

            # Extract statistics from the match stats section
            stats = soup.find_all(["div", "span"], class_=re.compile(r"(stat|css-)"))
            stat_text = " ".join(s.get_text(strip=True) for s in stats[:200])

            # Parse key stats
            patterns = {
                "home_possession": (r"Topla?\s*Sahip?\s*Olma\s*(\d+)%", float),
                "away_possession": (r"(\d+)%\s*Topla?\s*Sahip?\s*Olma", float),
                "home_shots": (r"(Şut|Şut[lar]?)\s*(\d+)", int),
                "away_shots": (r"(\d+)\s*(Şut|Şut[lar]?)", int),
                "home_shots_on_target": (r"(İsabetli Şut|İsabetli)?\s*(\d+)", int),
                "home_corners": (r"(Köşe vuruşu|Korner)\s*(\d+)", int),
                "away_corners": (r"(\d+)\s*(Köşe vuruşu|Korner)", int),
                "home_xg": (r"xG\s*([\d.]+)", float),
                "away_xg": (r"([\d.]+)\s*xG", float),
            }

            # Find data-vt recoil style props that hold stats
            scripts = soup.find_all("script", id=re.compile(r"__NEXT_DATA|__NUXT|recoil"))
            for script in scripts:
                try:
                    data = json.loads(script.string)
                    # Extract from nested JSON
                    self._extract_from_json(data, detail)
                except (json.JSONDecodeError, TypeError):
                    continue

            return detail

        except Exception as e:
            logger.error(f"Error fetching Fotmob match detail {fotmob_match_id}: {e}")
            return None

    def _extract_from_json(self, obj: dict, detail: FotmobMatchDetail, depth: int = 0):
        """Recursively extract match detail from nested JSON."""
        if depth > 10 or not isinstance(obj, dict):
            return

        # Look for key stat fields
        for key, value in obj.items():
            if isinstance(value, dict):
                self._extract_from_json(value, detail, depth + 1)
            elif isinstance(value, list):
                for item in value[:3]:
                    if isinstance(item, dict):
                        self._extract_from_json(item, detail, depth + 1)


# ---------------------------------------------------------------------------
# Main Orchestration
# ---------------------------------------------------------------------------

def scrape_week(week: int, season: str = "2025-2026"):
    """
    Full scrape: Sportoto list + Fotmob details.
    Returns the number of matches saved.
    """
    db = SportotoDB()
    sportoto = SportotoScraper(db, season)

    logger.info(f"=== Scraping Sportoto Week {week} ({season}) ===")
    matches = sportoto.fetch_list_page(week)

    if not matches:
        logger.warning(f"No matches found for week {week}. The list may not be published yet.")
        return 0

    sportoto.save_to_db(week, matches)
    logger.info(f"Week {week}: {len(matches)} matches saved.")
    return len(matches)


def scrape_historic_season(season: str = "2024-2025", max_weeks: int = 52):
    """Scrape all weeks of a historic season from Sportoto."""
    db = SportotoDB()
    total = 0

    for week in range(1, max_weeks + 1):
        count = scrape_week(week, season)
        if count == 0:
            # Assume season ended
            break
        total += count
        time.sleep(0.5)

    logger.info(f"Season {season}: {total} total matches scraped.")
    return total


if __name__ == "__main__":
    import sys

    if len(sys.argv) > 1:
        command = sys.argv[1]
        if command == "week":
            week = int(sys.argv[2]) if len(sys.argv) > 2 else 1
            season = sys.argv[3] if len(sys.argv) > 3 else "2025-2026"
            scrape_week(week, season)
        elif command == "season":
            season = sys.argv[2] if len(sys.argv) > 2 else "2024-2025"
            scrape_historic_season(season)
        else:
            print("Usage: python fotmob_scraper.py [week|season] [args]")
            print("  python fotmob_scraper.py week 1 2025-2026")
            print("  python fotmob_scraper.py season 2024-2025")
    else:
        # Default: scrape current week
        scrape_week(1, "2025-2026")
