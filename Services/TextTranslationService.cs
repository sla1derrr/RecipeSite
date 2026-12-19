using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;

namespace RecipeSite.Services
{
    /// <summary>
    /// Fast, aggressively cached, batched server-side translation layer with circuit breaker.
    /// Uses instant built-in culinary dictionaries + 24h in-memory cache + MyMemory API
    /// (zero client-side Google Translate widget, zero DOM mutation, zero lag).
    /// </summary>
    public class TextTranslationService
    {
        private static readonly Regex NeedsRussianRegex = new(@"[A-Za-zĄąĆćĘęŁłŃńÓóŚśŹźŻż]", RegexOptions.Compiled);
        private static DateTime _myMemoryCircuitUntilUtc = DateTime.MinValue;

        private readonly HttpClient _http;
        private readonly IMemoryCache _cache;

        public TextTranslationService(HttpClient http, IMemoryCache cache)
        {
            _http = http;
            _http.Timeout = TimeSpan.FromMilliseconds(3200);
            _cache = cache;
        }

        public static bool IsForeign(string? text) =>
            !string.IsNullOrWhiteSpace(text) && NeedsRussianRegex.IsMatch(text);

        public async Task<string> TranslateAsync(string? text, string sourceLang, string targetLang)
        {
            if (string.IsNullOrWhiteSpace(text)) return text ?? string.Empty;
            if (sourceLang.Equals(targetLang, StringComparison.OrdinalIgnoreCase)) return text;

            var trimmed = text.Trim();
            var cacheKey = CacheKey(sourceLang, targetLang, trimmed);
            if (_cache.TryGetValue(cacheKey, out string? cached) && !string.IsNullOrEmpty(cached))
                return cached;

            if (trimmed.Length <= 420)
            {
                var translated = await CallMyMemoryAsync(trimmed, sourceLang, targetLang);
                if (!string.IsNullOrEmpty(translated))
                {
                    var normalized = MatchCase(trimmed, translated);
                    _cache.Set(cacheKey, normalized, TimeSpan.FromHours(24));
                    return normalized;
                }
                return text;
            }

            // Translate up to 8 chunks in parallel (covers ~3,400 chars), preserving any remainder verbatim
            var blocks = SplitLongText(trimmed, 420);
            var results = blocks.ToArray();
            var limit = Math.Min(blocks.Count, 8);
            var tasks = new List<Task>(limit);

            for (int i = 0; i < limit; i++)
            {
                int idx = i;
                tasks.Add(Task.Run(async () =>
                {
                    var part = await CallMyMemoryAsync(blocks[idx], sourceLang, targetLang);
                    if (!string.IsNullOrEmpty(part)) results[idx] = part;
                }));
            }

            await Task.WhenAll(tasks);
            var combined = string.Join("\n\n", results);
            if (!combined.Equals(trimmed, StringComparison.Ordinal))
            {
                _cache.Set(cacheKey, combined, TimeSpan.FromHours(24));
            }
            return combined;
        }

        public async Task<string> TranslateIngredientAsync(string ingredient, string sourceLang, string targetLang)
        {
            if (string.IsNullOrWhiteSpace(ingredient)) return string.Empty;
            if (sourceLang.Equals(targetLang, StringComparison.OrdinalIgnoreCase)) return ingredient.Trim();

            if (sourceLang.Equals("en", StringComparison.OrdinalIgnoreCase))
            {
                var fast = IngredientTranslator.TryTranslateFromEnglish(ingredient, targetLang);
                if (!string.IsNullOrEmpty(fast)) return fast;
            }

            return await TranslateAsync(ingredient, sourceLang, targetLang);
        }

        public async Task<List<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string sourceLang, string targetLang)
        {
            var output = new List<string>(texts.Count);
            if (texts.Count == 0) return output;

            if (sourceLang.Equals(targetLang, StringComparison.OrdinalIgnoreCase))
            {
                output.AddRange(texts);
                return output;
            }

            var shortIndices = new List<int>();
            var shortTexts = new List<string>();
            var longItems = new List<(int Index, string Text)>();

            for (int i = 0; i < texts.Count; i++)
            {
                var raw = texts[i] ?? string.Empty;
                var trimmed = raw.Trim();

                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    output.Add(raw);
                    continue;
                }

                if (sourceLang.Equals("en", StringComparison.OrdinalIgnoreCase))
                {
                    var dictHit = IngredientTranslator.TryTranslateFromEnglish(trimmed, targetLang);
                    if (!string.IsNullOrEmpty(dictHit))
                    {
                        output.Add(dictHit);
                        continue;
                    }
                }

                var cacheKey = CacheKey(sourceLang, targetLang, trimmed);
                if (_cache.TryGetValue(cacheKey, out string? cached) && !string.IsNullOrEmpty(cached))
                {
                    output.Add(cached);
                    continue;
                }

                output.Add(raw);

                if (trimmed.Length > 260 || trimmed.Contains('\n'))
                {
                    longItems.Add((i, trimmed));
                }
                else
                {
                    shortIndices.Add(i);
                    shortTexts.Add(trimmed);
                }
            }

            if (DateTime.UtcNow < _myMemoryCircuitUntilUtc)
                return output;

            var tasks = new List<Task>();

            // Translate long fields (e.g. cooking instructions) via paragraph chunking
            foreach (var longItem in longItems)
            {
                var li = longItem;
                tasks.Add(Task.Run(async () =>
                {
                    output[li.Index] = await TranslateAsync(li.Text, sourceLang, targetLang);
                }));
            }

            // Pack short items (titles, ingredients, amounts) into compact <= 420 char newline batches
            var chunks = BuildChunks(shortIndices, shortTexts, maxChars: 420, maxChunks: 5);
            foreach (var chunk in chunks)
            {
                var c = chunk;
                tasks.Add(Task.Run(async () =>
                {
                    var joined = string.Join("\n", c.Texts);
                    var translatedJoined = await CallMyMemoryAsync(joined, sourceLang, targetLang);
                    if (string.IsNullOrEmpty(translatedJoined)) return;

                    var lines = translatedJoined.Split('\n', StringSplitOptions.None);
                    if (lines.Length == c.Texts.Count)
                    {
                        for (int k = 0; k < lines.Length; k++)
                        {
                            var val = MatchCase(c.Texts[k], lines[k].Trim());
                            if (!string.IsNullOrEmpty(val))
                            {
                                output[c.Indices[k]] = val;
                                _cache.Set(CacheKey(sourceLang, targetLang, c.Texts[k]), val, TimeSpan.FromHours(24));
                            }
                        }
                    }
                    else if (c.Texts.Count == 1)
                    {
                        var val = MatchCase(c.Texts[0], translatedJoined.Trim());
                        if (!string.IsNullOrEmpty(val))
                        {
                            output[c.Indices[0]] = val;
                            _cache.Set(CacheKey(sourceLang, targetLang, c.Texts[0]), val, TimeSpan.FromHours(24));
                        }
                    }
                }));
            }

            if (tasks.Count > 0)
                await Task.WhenAll(tasks);

            return output;
        }

        public Task<string> IngredientToRussianAsync(string name) =>
            IsForeign(name) ? TranslateIngredientAsync(name, "en", "ru") : Task.FromResult(name);

        public Task<string> ToRussianAsync(string text) =>
            IsForeign(text) ? TranslateAsync(text, "en", "ru") : Task.FromResult(text);

        private async Task<string?> CallMyMemoryAsync(string text, string sourceLang, string targetLang)
        {
            if (DateTime.UtcNow < _myMemoryCircuitUntilUtc || string.IsNullOrWhiteSpace(text))
                return null;

            var src = sourceLang.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "en" : sourceLang;
            var langPair = $"{src}|{targetLang}";

            try
            {
                var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={Uri.EscapeDataString(langPair)}";
                using var response = await _http.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    _myMemoryCircuitUntilUtc = DateTime.UtcNow.AddSeconds(45);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync();
                using var doc = await JsonDocument.ParseAsync(stream);

                if (doc.RootElement.TryGetProperty("quotaFinished", out var quota) &&
                    quota.ValueKind == JsonValueKind.True)
                {
                    _myMemoryCircuitUntilUtc = DateTime.UtcNow.AddMinutes(5);
                    return null;
                }

                if (doc.RootElement.TryGetProperty("responseStatus", out var statusEl) &&
                    statusEl.ValueKind == JsonValueKind.Number && statusEl.GetInt32() != 200)
                {
                    return null;
                }

                if (doc.RootElement.TryGetProperty("responseData", out var data) &&
                    data.TryGetProperty("translatedText", out var textEl))
                {
                    var result = textEl.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(result) &&
                        !result.Contains("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
                    {
                        return System.Net.WebUtility.HtmlDecode(result);
                    }
                }

                return null;
            }
            catch
            {
                _myMemoryCircuitUntilUtc = DateTime.UtcNow.AddSeconds(30);
                return null;
            }
        }

        private static List<string> SplitLongText(string text, int maxLen)
        {
            var result = new List<string>();
            var paragraphs = text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var current = new StringBuilder();

            foreach (var rawPara in paragraphs)
            {
                var para = rawPara.Trim();
                if (para.Length == 0) continue;

                if (para.Length > maxLen)
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }

                    // Split long paragraph by sentences
                    var sentences = Regex.Split(para, @"(?<=[.!?])\s+");
                    foreach (var s in sentences)
                    {
                        if (current.Length + s.Length + 1 > maxLen && current.Length > 0)
                        {
                            result.Add(current.ToString());
                            current.Clear();
                        }
                        if (current.Length > 0) current.Append(' ');
                        current.Append(s.Length <= maxLen ? s : s[..maxLen]);
                    }
                    continue;
                }

                if (current.Length + para.Length + 1 > maxLen && current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }

                if (current.Length > 0) current.Append('\n');
                current.Append(para);
            }

            if (current.Length > 0)
                result.Add(current.ToString());

            return result;
        }

        private static List<(List<int> Indices, List<string> Texts)> BuildChunks(
            List<int> indices, List<string> texts, int maxChars, int maxChunks)
        {
            var chunks = new List<(List<int> Indices, List<string> Texts)>();
            var curIdx = new List<int>();
            var curTxt = new List<string>();
            int curLen = 0;

            for (int i = 0; i < texts.Count; i++)
            {
                var t = texts[i];
                if (curTxt.Count > 0 && curLen + t.Length + 1 > maxChars)
                {
                    chunks.Add((curIdx, curTxt));
                    if (chunks.Count >= maxChunks) return chunks;
                    curIdx = new List<int>();
                    curTxt = new List<string>();
                    curLen = 0;
                }

                curIdx.Add(indices[i]);
                curTxt.Add(t);
                curLen += t.Length + 1;
            }

            if (curTxt.Count > 0 && chunks.Count < maxChunks)
            {
                chunks.Add((curIdx, curTxt));
            }

            return chunks;
        }

        private static string MatchCase(string original, string translated)
        {
            if (string.IsNullOrEmpty(translated) || string.IsNullOrEmpty(original)) return translated;
            if (char.IsUpper(original[0]) && char.IsLower(translated[0]))
                return char.ToUpper(translated[0]) + translated[1..];
            return translated;
        }

        private static string CacheKey(string sourceLang, string targetLang, string text) =>
            $"tr2:{sourceLang}:{targetLang}:{text}";
    }
}
