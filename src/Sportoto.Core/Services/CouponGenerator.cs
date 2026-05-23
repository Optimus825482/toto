using Sportoto.Core.Models;

namespace Sportoto.Core.Services;

/// <summary>
/// Spor Toto resmi kurallarına uygun kupon oluşturucu.
/// 
/// Kurallar:
/// - Haftalık 15 maç listesi
/// - Her maç için 3 seçenek: 1 (ev sahibi), 0 (beraberlik), 2 (deplasman)
/// - A, B, C, D — 4 kolon
/// - Her kolonun iptal kutucuğu
/// - Misli: bedeli ve kazancı katlar (1-9 arası + çarpanlar)
/// - Sistemli: birden fazla tahmin → kombinasyon artışı
///   Örn: 3 maçta 2'li tahmin + 1 maçta 3'lü tahmin = 2³ × 3¹ = 24 kolon
/// </summary>
public static class CouponGenerator
{
    /// <summary>Sistemli kombinasyon tablosu hesaplama.
    /// İki ihtimalli maç sayısı × üç ihtimalli maç sayısı → kolon adedi.
    /// </summary>
    public static long CalculateSystemColumns(int doublePickCount, int triplePickCount)
    {
        return (long)Math.Pow(2, doublePickCount) * (long)Math.Pow(3, triplePickCount);
    }

    /// <summary>Kupon bedeli hesaplama.
    /// Kolon bedeli (1 TL) × toplam kolon adedi × misli.
    /// </summary>
    public static decimal CalculateCouponCost(long totalColumns, int misli)
    {
        return totalColumns * misli * 1m; // 1 TL per column
    }

    /// <summary>
    /// Tahmin motoru sonuçlarından otomatik kupon oluşturur.
    /// Her maç için güven eşiğine göre seçim yapar:
    /// - Yüksek güven (>65%): tek tahmin (banko)
    /// - Orta güven (45-65%): çift tahmin (en zayıf ihtimali ele)
    /// - Düşük güven (<45%): üçlü tahmin (tüm seçenekler)
    /// </summary>
    public static SportotoCoupon AutoGenerate(
        IReadOnlyList<MatchPrediction> matches,
        int misli = 1,
        double highConfidenceThreshold = 0.65,
        double mediumConfidenceThreshold = 0.45)
    {
        if (matches == null || matches.Count == 0)
            throw new ArgumentException("En az bir maç gereklidir.");

        if (matches.Count > 15)
            throw new ArgumentException("Spor Toto en fazla 15 maç içerir.");

        var columns = new List<CouponColumn>
        {
            new() { Label = "A", IsCancelled = false },
            new() { Label = "B", IsCancelled = false },
            new() { Label = "C", IsCancelled = false },
            new() { Label = "D", IsCancelled = false },
        };

        // A kolonu: otomatik strateji
        foreach (var match in matches)
        {
            var selections = DetermineSelections(match, highConfidenceThreshold, mediumConfidenceThreshold);
            columns[0].Selections[match.MatchOrder] = selections;

            // B kolonu: daha agresif (tek tahminleri çifte çevir)
            var bSelections = new List<string>(selections);
            if (bSelections.Count == 1 && match.Confidence < 0.80)
            {
                // İkinci en olası sonucu ekle
                var second = GetSecondMostLikely(match);
                if (!bSelections.Contains(second))
                    bSelections.Add(second);
            }
            columns[1].Selections[match.MatchOrder] = bSelections;

            // C kolonu: riske girmeden, sadece yüksek güven
            var cSelections = new List<string>();
            if (match.Confidence >= highConfidenceThreshold)
                cSelections.Add(match.PredictedResult);
            else
            {
                var sorted = SortByProbability(match);
                cSelections.Add(sorted[0]);
                cSelections.Add(sorted[1]);
            }
            columns[2].Selections[match.MatchOrder] = cSelections;

            // D kolonu: tam sistemli (düzensiz maçlar için üçlü)
            var dSelections = new List<string>();
            if (match.Confidence < mediumConfidenceThreshold)
                dSelections.AddRange(new[] { "1", "0", "2" }); // full bank
            else if (match.Confidence < highConfidenceThreshold)
                dSelections.AddRange(selections);
            else
                dSelections.Add(match.PredictedResult);
            columns[3].Selections[match.MatchOrder] = dSelections;
        }

        return BuildCoupon(matches, columns, misli);
    }

    /// <summary>
    /// Sistemli kupon: N maçı banko (garanti), kalan maçlar çift/üçlü tahmin.
    /// Spor Toto resmi kural: banko maçlar + sistemli maçlar.
    /// </summary>
    public static SportotoCoupon GenerateSystemCoupon(
        IReadOnlyList<MatchPrediction> matches,
        int bankoCount,
        int misli = 1)
    {
        if (matches == null || matches.Count == 0)
            throw new ArgumentException("En az bir maç gereklidir.");
        if (bankoCount >= matches.Count)
            throw new ArgumentException("Banko sayısı toplam maç sayısından az olmalıdır.");
        if (bankoCount < 1)
            throw new ArgumentException("En az 1 banko maç gereklidir.");

        var columns = new List<CouponColumn>
        {
            new() { Label = "A", IsCancelled = true },  // Sadece A kolonu aktif
            new() { Label = "B", IsCancelled = true },
            new() { Label = "C", IsCancelled = true },
            new() { Label = "D", IsCancelled = true },
        };

        // Güvene göre sırala, en yüksek N taneyi banko yap
        var sorted = matches.OrderByDescending(m => m.Confidence).ToList();
        var bankoMatches = sorted.Take(bankoCount).ToHashSet();
        var sistemMatches = sorted.Skip(bankoCount).ToList();

        foreach (var match in matches)
        {
            if (bankoMatches.Contains(match))
            {
                // Banko: tek tahmin
                columns[0].Selections[match.MatchOrder] = new List<string> { match.PredictedResult };
            }
            else
            {
                // Sistemli: çift tahmin (en zayıfı ele)
                columns[0].Selections[match.MatchOrder] =
                    GetDoubleSelection(match);
            }
        }

        var coupon = BuildCoupon(matches, columns, misli);
        coupon.Label = $"Sistemli ({bankoCount}B/{matches.Count - bankoCount}S)";
        return coupon;
    }

    /// <summary>Tek bir kolon için maç bazlı seçimden kupon oluştur.</summary>
    public static SportotoCoupon FromColumnSelections(
        IReadOnlyList<MatchPrediction> matches,
        Dictionary<string, List<string>> selectionsPerMatch,
        string columnLabel = "A",
        int misli = 1)
    {
        var columns = new List<CouponColumn>
        {
            new() { Label = "A", IsCancelled = columnLabel != "A" },
            new() { Label = "B", IsCancelled = columnLabel != "B" },
            new() { Label = "C", IsCancelled = columnLabel != "C" },
            new() { Label = "D", IsCancelled = columnLabel != "D" },
        };

        var activeColumn = columns.First(c => c.Label == columnLabel);
        foreach (var match in matches)
        {
            if (selectionsPerMatch.TryGetValue(match.MatchOrder.ToString(), out var sel) ||
                selectionsPerMatch.TryGetValue($"{match.MatchOrder}", out sel))
            {
                activeColumn.Selections[match.MatchOrder] = sel.Count > 0 ? sel : new List<string> { match.PredictedResult };
            }
            else
            {
                activeColumn.Selections[match.MatchOrder] = new List<string> { match.PredictedResult };
            }
        }

        return BuildCoupon(matches, columns, misli);
    }

    #region Private Helpers

    private static List<string> DetermineSelections(
        MatchPrediction match,
        double highThreshold,
        double mediumThreshold)
    {
        var sorted = SortByProbability(match);

        if (match.Confidence >= highThreshold)
        {
            // Yüksek güven: tek tahmin (banko)
            return new List<string> { sorted[0] };
        }
        else if (match.Confidence >= mediumThreshold)
        {
            // Orta güven: çift tahmin (en zayıfı ele)
            return new List<string> { sorted[0], sorted[1] };
        }
        else
        {
            // Düşük güven: üçlü tahmin (tüm seçenekler)
            return new List<string> { "1", "0", "2" };
        }
    }

    private static List<string> SortByProbability(MatchPrediction match)
    {
        var probs = new[]
        {
            (Outcome: "1", Prob: match.ProbHome),
            (Outcome: "0", Prob: match.ProbDraw),
            (Outcome: "2", Prob: match.ProbAway),
        }.OrderByDescending(p => p.Prob).ToList();

        return probs.Select(p => p.Outcome).ToList();
    }

    private static string GetSecondMostLikely(MatchPrediction match)
    {
        var sorted = SortByProbability(match);
        return sorted[1];
    }

    private static List<string> GetDoubleSelection(MatchPrediction match)
    {
        var sorted = SortByProbability(match);
        return new List<string> { sorted[0], sorted[1] };
    }

    private static SportotoCoupon BuildCoupon(
        IReadOnlyList<MatchPrediction> matches,
        List<CouponColumn> columns,
        int misli)
    {
        // Her aktif kolon için kombinasyon hesapla
        long totalColumns = 0;
        var columnDetails = new List<ColumnDetail>();

        foreach (var col in columns)
        {
            if (col.IsCancelled)
            {
                columnDetails.Add(new ColumnDetail
                {
                    Label = col.Label,
                    IsCancelled = true,
                    ColumnCount = 0,
                    Cost = 0m
                });
                continue;
            }

            long colColumns = 1;
            int doublePicks = 0;
            int triplePicks = 0;

            for (int i = 1; i <= 15; i++)
            {
                if (col.Selections.TryGetValue(i, out var sel))
                {
                    colColumns *= sel.Count;
                    if (sel.Count == 2) doublePicks++;
                    if (sel.Count == 3) triplePicks++;
                }
            }

            var colCost = colColumns * misli * 1m;
            totalColumns += colColumns;

            columnDetails.Add(new ColumnDetail
            {
                Label = col.Label,
                IsCancelled = false,
                DoublePicks = doublePicks,
                TriplePicks = triplePicks,
                ColumnCount = colColumns,
                Cost = colCost
            });
        }

        var totalCost = columnDetails.Sum(c => c.Cost);
        if (totalCost == 0)
            totalCost = 1m; // minimum bedel

        // Maç ayrıntılarını oluştur
        var matchDetails = new List<CouponMatchDetail>();
        foreach (var m in matches.OrderBy(m => m.MatchOrder))
        {
            // A kolonundaki seçimleri al (referans)
            var aSelections = columns[0].Selections.TryGetValue(m.MatchOrder, out var aSel)
                ? aSel : new List<string> { m.PredictedResult };

            matchDetails.Add(new CouponMatchDetail
            {
                MatchOrder = m.MatchOrder,
                HomeTeamName = m.HomeTeamName,
                AwayTeamName = m.AwayTeamName,
                League = m.League,
                SelectionA = columns[0].IsCancelled ? "-" : string.Join("/", aSelections),
                SelectionB = columns[1].IsCancelled ? "-"
                    : string.Join("/", columns[1].Selections.TryGetValue(m.MatchOrder, out var bSel) ? bSel : aSelections),
                SelectionC = columns[2].IsCancelled ? "-"
                    : string.Join("/", columns[2].Selections.TryGetValue(m.MatchOrder, out var cSel) ? cSel : aSelections),
                SelectionD = columns[3].IsCancelled ? "-"
                    : string.Join("/", columns[3].Selections.TryGetValue(m.MatchOrder, out var dSel) ? dSel : aSelections),
                PredictedResult = m.PredictedResult,
                Confidence = m.Confidence,
                ProbHome = m.ProbHome,
                ProbDraw = m.ProbDraw,
                ProbAway = m.ProbAway,
                IsBanko = aSelections.Count == 1,
            });
        }

        return new SportotoCoupon
        {
            Label = $"Kupon {DateTime.Now:dd.MM.yyyy HH:mm}",
            CreatedAt = DateTime.UtcNow,
            Misli = misli,
            TotalCost = totalCost,
            MatchDetails = matchDetails,
            Columns = columnDetails,
        };
    }

    #endregion
}

#region Models

/// <summary>Tahmin motoru → Kupon oluşturma için maç girdisi.</summary>
public class MatchPrediction
{
    public int MatchOrder { get; set; }
    public string HomeTeamName { get; set; } = string.Empty;
    public string AwayTeamName { get; set; } = string.Empty;
    public string League { get; set; } = string.Empty;
    public double ProbHome { get; set; }
    public double ProbDraw { get; set; }
    public double ProbAway { get; set; }
    public string PredictedResult { get; set; } = "1";
    public double Confidence { get; set; }
    public int HomeTeamId { get; set; }
    public int AwayTeamId { get; set; }
}

/// <summary>Kolon (A/B/C/D) seçimleri.</summary>
public class CouponColumn
{
    public string Label { get; set; } = "A";
    public bool IsCancelled { get; set; }
    /// <summary>MatchOrder → Seçilen sonuçlar liste (1, 0, 2).</summary>
    public Dictionary<int, List<string>> Selections { get; set; } = new();
}

/// <summary>Spor Toto kupon sonucu.</summary>
public class SportotoCoupon
{
    public string Label { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public int Misli { get; set; } = 1;
    public decimal TotalCost { get; set; }
    public List<CouponMatchDetail> MatchDetails { get; set; } = new();
    public List<ColumnDetail> Columns { get; set; } = new();

    /// <summary>Toplam aktif kolon adedi.</summary>
    public long TotalActiveColumns => Columns.Where(c => !c.IsCancelled).Sum(c => c.ColumnCount);

    /// <summary>Toplam kupon bedeli (misli dahil).</summary>
    public decimal TotalCouponCost => Columns.Where(c => !c.IsCancelled).Sum(c => c.Cost);

    /// <summary>Banko maç sayısı (A kolonunda tek tahmin edilenler).</summary>
    public int BankoCount => MatchDetails.Count(m => m.IsBanko);

    /// <summary>Sistemli (çoklu tahmin) maç sayısı.</summary>
    public int SystemCount => MatchDetails.Count(m => !m.IsBanko);
}

/// <summary>Kupon maç ayrıntısı (A/B/C/D seçimleri dahil).</summary>
public class CouponMatchDetail
{
    public int MatchOrder { get; set; }
    public string HomeTeamName { get; set; } = string.Empty;
    public string AwayTeamName { get; set; } = string.Empty;
    public string League { get; set; } = string.Empty;
    public string SelectionA { get; set; } = "-";
    public string SelectionB { get; set; } = "-";
    public string SelectionC { get; set; } = "-";
    public string SelectionD { get; set; } = "-";
    public string PredictedResult { get; set; } = "1";
    public double Confidence { get; set; }
    public double ProbHome { get; set; }
    public double ProbDraw { get; set; }
    public double ProbAway { get; set; }
    public bool IsBanko { get; set; }
    public string DisplayMatch => $"{MatchOrder}. {HomeTeamName} - {AwayTeamName}";
    public string ConfidenceLabel => Confidence switch
    {
        >= 0.70 => "🔥 Yüksek",
        >= 0.50 => "⚡ Orta",
        _ => "⚠️ Düşük"
    };
}

/// <summary>Kolon detayı (A/B/C/D).</summary>
public class ColumnDetail
{
    public string Label { get; set; } = "A";
    public bool IsCancelled { get; set; }
    public int DoublePicks { get; set; }
    public int TriplePicks { get; set; }
    public long ColumnCount { get; set; }
    public decimal Cost { get; set; }
    public string Info => IsCancelled ? "İPTAL" : $"{ColumnCount} kolon ({DoublePicks}×2, {TriplePicks}×3) = {Cost:C0}";
}

#endregion