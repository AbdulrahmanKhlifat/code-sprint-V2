using System.Text.RegularExpressions;
using backend.DTOs;

namespace backend.Business;

public record GuideArticle(
    int ArticleNumber,
    int PageNumber,
    string Title,
    string RawText,
    string NormalizedText,
    IReadOnlyList<string> RuleCodes);

public interface IGuideIndexService
{
    bool IsLoaded { get; }
    int ArticleCount { get; }
    int PageCount { get; }
    string? SourcePath { get; }
    void Reload(string? explicitPath = null);
    IReadOnlyList<(GuideArticle Article, double Score)> Search(string query, int topK = 3);
    GuideArticle? GetArticle(int articleNumber);
    IReadOnlyList<GuideCitationDto> GetCitationsForRule(string ruleCode);
    bool IsVerbatimSubstring(string candidateQuote);
    string ExtractBestVerbatimSentence(GuideArticle article, string query);
}

/// <summary>
/// S1 / S2 / S6 Registration Guide Indexer & Verbatim Quote Verifier.
/// Dynamically loads guide/registration-guide.md (zero hardcoded answers),
/// indexes all articles & page numbers, normalizes Arabic/English queries,
/// and verifies every returned quote is an exact substring of the loaded guide.
/// </summary>
public partial class GuideIndexService : IGuideIndexService
{
    private string _rawGuideText = string.Empty;
    private List<GuideArticle> _articles = [];
    private int _pageCount;

    public bool IsLoaded => _articles.Count > 0;
    public int ArticleCount => _articles.Count;
    public int PageCount => _pageCount;
    public string? SourcePath { get; private set; }

    // Rule-to-Article mapping from hackathon specification (Section 3)
    private static readonly Dictionary<string, int[]> RuleArticleMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["R1"] = [6],
        ["R2"] = [7],
        ["R3"] = [9],
        ["R4"] = [3, 4, 5],
        ["R5"] = [10],
        ["R6"] = [8],
        ["R7"] = [12],
        ["R8"] = [10],
        ["R9"] = [11]
    };

    // Bilingual academic term expansion so English & Arabic queries match the Arabic/English guide
    private static readonly Dictionary<string, string[]> BilingualTermExpansions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["probation"]    = ["انذار", "الانذار", "مراقبه", "اكاديمي", "12", "معدل"],
        ["repeat"]       = ["اعاده", "تكرار", "ماده", "ناجحه", "اقل", "c"],
        ["retake"]       = ["اعاده", "تكرار", "ماده", "ناجحه", "c"],
        ["prerequisite"] = ["متطلب", "سابق", "نجاح", "علامه", "d"],
        ["corequisite"]  = ["متطلب", "متزامن", "مرافق"],
        ["overload"]     = ["عبء", "اضافي", "18", "21", "مرشد", "معدل"],
        ["credit"]       = ["ساعات", "ساعه", "عبء", "حد", "ادني", "اقصي", "12", "18"],
        ["credits"]      = ["ساعات", "ساعه", "عبء", "حد", "ادني", "اقصي", "12", "18"],
        ["load"]         = ["عبء", "ساعات", "دراسي", "12", "18", "21"],
        ["maximum"]      = ["اقصي", "الحد", "18", "21", "12"],
        ["minimum"]      = ["ادني", "الحد", "12"],
        ["clash"]        = ["تعارض", "اوقات", "محاضرات", "دقيقه"],
        ["overlap"]      = ["تعارض", "تداخل", "محاضرات", "دقيقه"],
        ["conflict"]     = ["تعارض", "تداخل", "محاضرات"],
        ["seat"]         = ["مقعد", "مقاعد", "شعبه", "سعه"],
        ["seats"]        = ["مقعد", "مقاعد", "شعبه", "سعه"],
        ["section"]      = ["شعبه", "شعب", "ماده"],
        ["offered"]      = ["مطروحه", "طرح", "فصل"],
        ["hard"]         = ["صعبه", "صعوبه", "مادتين", "مستوي", "4", "5"],
        ["difficult"]    = ["صعبه", "صعوبه", "مادتين", "مستوي", "4", "5"],
        ["withdraw"]     = ["انسحاب", "منسحب", "سحب", "w"],
        ["incomplete"]   = ["غير مكتمل", "مؤجل", "i"],
        ["gpa"]          = ["معدل", "تراكمي", "فصلي", "نقاط"],
        ["advisor"]      = ["مرشد", "موافقه", "اكاديمي", "اتحاد"],
        ["graduation"]   = ["تخرج", "خريج", "متوقع"]
    };

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "is", "are", "a", "an", "in", "on", "of", "to", "for", "and", "or", "can", "i", "my",
        "what", "when", "where", "how", "do", "does", "if", "at", "by", "with", "from", "that", "this",
        "في", "من", "الي", "علي", "عن", "هل", "ما", "متي", "اين", "وين", "كيف", "او", "و", "ان", "لا", "اذا", "كان"
    };

    public GuideIndexService()
    {
        Reload();
    }

    public void Reload(string? explicitPath = null)
    {
        var path = ResolveGuidePath(explicitPath);
        if (path is null || !File.Exists(path))
        {
            _rawGuideText = string.Empty;
            _articles = [];
            _pageCount = 0;
            SourcePath = null;
            return;
        }

        SourcePath = path;
        _rawGuideText = File.ReadAllText(path);
        ParseGuideMarkdown(_rawGuideText);
    }

    public IReadOnlyList<(GuideArticle Article, double Score)> Search(string query, int topK = 3)
    {
        if (!IsLoaded || string.IsNullOrWhiteSpace(query))
            return [];

        var queryTokens = ExtractExpandedTokens(query);
        if (queryTokens.Count == 0)
            return [];

        var scored = new List<(GuideArticle Article, double Score)>();

        foreach (var article in _articles)
        {
            double score = 0;
            var matchedDistinct = 0;

            foreach (var (token, weight) in queryTokens)
            {
                if (article.NormalizedText.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    score += weight;
                    matchedDistinct++;
                }
            }

            // Bonus if the query explicitly mentions this article number (e.g. "المادة 12" or "article 12")
            var artNumMatch = ExplicitArticleNumberRegex().Match(ArabicTextNormalizer.NormalizeArabic(query));
            if (artNumMatch.Success &&
                int.TryParse(artNumMatch.Groups[1].Value, out var requestedArt) &&
                requestedArt == article.ArticleNumber)
            {
                score += 10.0;
                matchedDistinct++;
            }

            if (matchedDistinct > 0 && score >= 1.5)
            {
                scored.Add((article, score));
            }
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Article.ArticleNumber)
            .Take(topK)
            .ToList();
    }

    public GuideArticle? GetArticle(int articleNumber) =>
        _articles.FirstOrDefault(a => a.ArticleNumber == articleNumber);

    public IReadOnlyList<GuideCitationDto> GetCitationsForRule(string ruleCode)
    {
        if (!IsLoaded || !RuleArticleMap.TryGetValue(ruleCode, out var articleNumbers))
            return [];

        var citations = new List<GuideCitationDto>();
        foreach (var num in articleNumbers)
        {
            var art = GetArticle(num);
            if (art is null) continue;

            var quote = ExtractBestVerbatimSentence(art, string.Empty);
            if (!string.IsNullOrWhiteSpace(quote) && IsVerbatimSubstring(quote))
            {
                citations.Add(new GuideCitationDto(art.ArticleNumber, art.PageNumber, quote, ruleCode.ToUpperInvariant()));
            }
        }
        return citations;
    }

    public bool IsVerbatimSubstring(string candidateQuote)
    {
        if (string.IsNullOrWhiteSpace(candidateQuote) || string.IsNullOrEmpty(_rawGuideText))
            return false;

        return _rawGuideText.Contains(candidateQuote.Trim(), StringComparison.Ordinal);
    }

    public string ExtractBestVerbatimSentence(GuideArticle article, string query)
    {
        // Split article raw text into non-empty lines/sentences while keeping exact substrings of _rawGuideText
        var lines = article.RawText
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length >= 15 && !l.StartsWith('#') && !l.StartsWith("---"))
            .ToList();

        if (lines.Count == 0)
            return article.RawText.Trim();

        var queryTokens = ExtractExpandedTokens(query);
        if (queryTokens.Count == 0)
            return lines[0];

        string bestLine = lines[0];
        double bestScore = -1;

        foreach (var line in lines)
        {
            var norm = ArabicTextNormalizer.NormalizeArabic(line);
            double s = 0;
            foreach (var (token, weight) in queryTokens)
            {
                if (norm.Contains(token, StringComparison.OrdinalIgnoreCase))
                    s += weight;
            }
            if (s > bestScore && IsVerbatimSubstring(line))
            {
                bestScore = s;
                bestLine = line;
            }
        }

        return bestLine;
    }

    private void ParseGuideMarkdown(string raw)
    {
        var articles = new List<GuideArticle>();
        var lines = raw.Split(['\r', '\n']);

        var currentPage = 1;
        int? currentArticleNum = null;
        var currentArticlePage = 1;
        var currentTitle = string.Empty;
        var currentLines = new List<string>();

        void FlushArticle()
        {
            if (!currentArticleNum.HasValue || currentLines.Count == 0) return;

            var text = string.Join('\n', currentLines).Trim();
            var norm = ArabicTextNormalizer.NormalizeArabic(text);
            var rules = RuleArticleMap
                .Where(kv => kv.Value.Contains(currentArticleNum.Value))
                .Select(kv => kv.Key)
                .ToList();

            articles.Add(new GuideArticle(
                ArticleNumber: currentArticleNum.Value,
                PageNumber: currentArticlePage,
                Title: currentTitle,
                RawText: text,
                NormalizedText: norm,
                RuleCodes: rules));
        }

        foreach (var line in lines)
        {
            var digitLine = ArabicTextNormalizer.NormalizeDigits(line);

            var pageMatch = PageMarkerRegex().Match(digitLine);
            if (pageMatch.Success && int.TryParse(pageMatch.Groups[1].Value, out var p))
            {
                currentPage = p;
                if (p > _pageCount) _pageCount = p;
                continue;
            }

            var artMatch = ArticleHeaderRegex().Match(digitLine);
            if (artMatch.Success && int.TryParse(artMatch.Groups[1].Value, out var artNum))
            {
                FlushArticle();
                currentArticleNum = artNum;
                currentArticlePage = currentPage;
                currentTitle = line.Trim().TrimStart('#', ' ', '*');
                currentLines = [line];
                continue;
            }

            if (currentArticleNum.HasValue)
            {
                currentLines.Add(line);
            }
        }

        FlushArticle();
        _articles = articles;
        if (_pageCount == 0 && articles.Count > 0)
            _pageCount = articles.Max(a => a.PageNumber);
    }

    private static List<(string Token, double Weight)> ExtractExpandedTokens(string query)
    {
        var normalized = ArabicTextNormalizer.NormalizeArabic(query).ToLowerInvariant();
        var rawTokens = TokenSplitRegex().Split(normalized)
            .Where(t => t.Length >= 2 && !StopWords.Contains(t))
            .Distinct()
            .ToList();

        var result = new List<(string Token, double Weight)>();
        foreach (var token in rawTokens)
        {
            result.Add((token, 2.0));

            // Strip Arabic definite article "ال" and proclitic prepositions ("لل", "بال", "وال", "كال", "فال")
            // so "للانذار", "بالانذار", "الانذار" all match "انذار" / "الانذار"
            if (token.StartsWith("ال") && token.Length > 4)
            {
                result.Add((token[2..], 1.5));
            }
            else if (token.StartsWith("لل") && token.Length > 4)
            {
                var stem = token[2..];
                result.Add(("ال" + stem, 2.0));
                result.Add((stem, 1.5));
            }
            else if ((token.StartsWith("بال") || token.StartsWith("وال") || token.StartsWith("كال") || token.StartsWith("فال")) && token.Length > 5)
            {
                var stem = token[3..];
                result.Add(("ال" + stem, 2.0));
                result.Add((stem, 1.5));
            }

            if (BilingualTermExpansions.TryGetValue(token, out var expansions))
            {
                foreach (var exp in expansions)
                {
                    result.Add((exp, 1.5));
                }
            }
        }

        return result;
    }

    private static string? ResolveGuidePath(string? explicitPath)
    {
        var candidates = new List<string?>
        {
            explicitPath,
            Environment.GetEnvironmentVariable("GUIDE_PATH"),
            Path.Combine(Directory.GetCurrentDirectory(), "data", "guide", "registration-guide.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "data", "guide", "registration-guide.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "data", "guide", "registration-guide.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", "..", "data", "guide", "registration-guide.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "guide", "registration-guide.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "guide", "registration-guide.md"),
            Path.Combine(AppContext.BaseDirectory, "data", "guide", "registration-guide.md")
        };

        return candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
    }

    [GeneratedRegex(@"(?:^|\s)(?:page|صفحة|صفحه)\s*[:：\-]?\s*(\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex PageMarkerRegex();

    [GeneratedRegex(@"^\s*(?:#{1,4}\s*)?(?:\*\*)?(?:المادة|الماده|article)\s*[\(\[]?\s*(\d{1,2})\s*[\)\]]?", RegexOptions.IgnoreCase)]
    private static partial Regex ArticleHeaderRegex();

    [GeneratedRegex(@"(?:الماده|article)\s*[\(\[]?\s*(\d{1,2})\s*[\)\]]?", RegexOptions.IgnoreCase)]
    private static partial Regex ExplicitArticleNumberRegex();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex TokenSplitRegex();
}
