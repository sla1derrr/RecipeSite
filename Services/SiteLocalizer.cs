using System.Globalization;

namespace RecipeSite.Services
{
    public class SiteLocalizer
    {
        public static readonly string[] SupportedLanguages = { "ru", "en", "pl", "uk" };

        public string Lang
        {
            get
            {
                var iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                return SupportedLanguages.Contains(iso) ? iso : "en";
            }
        }

        public string this[string key] => Get(key);

        public string Get(string key)
        {
            var lang = Lang;
            if (SiteTranslations.Strings.TryGetValue(lang, out var dict) && dict.TryGetValue(key, out var val))
                return val;
            if (SiteTranslations.Strings["en"].TryGetValue(key, out var enVal))
                return enVal;
            if (SiteTranslations.Strings["ru"].TryGetValue(key, out var ruVal))
                return ruVal;
            return key;
        }

        public string Format(string key, params object[] args)
        {
            var pattern = Get(key);
            try { return string.Format(CultureInfo.CurrentUICulture, pattern, args); }
            catch { return pattern; }
        }

        public string Category(string? rawCategory)
        {
            if (string.IsNullOrWhiteSpace(rawCategory)) return string.Empty;
            var lang = Lang;
            if (SiteTranslations.Categories.TryGetValue(lang, out var map) && map.TryGetValue(rawCategory.Trim(), out var translated))
                return translated;
            return rawCategory;
        }

        public string Area(string? rawArea)
        {
            if (string.IsNullOrWhiteSpace(rawArea)) return string.Empty;
            var lang = Lang;
            if (SiteTranslations.Areas.TryGetValue(lang, out var map) && map.TryGetValue(rawArea.Trim(), out var translated))
                return translated;
            return rawArea;
        }

        public string TimeEstimate(string? rawTime)
        {
            if (string.IsNullOrWhiteSpace(rawTime)) return string.Empty;
            var lang = Lang;
            if (lang == "ru") return rawTime;

            var s = rawTime.Trim();
            return lang switch
            {
                "en" => s.Replace("часа", "hrs").Replace("час", "hr").Replace("мин", "min"),
                "pl" => s.Replace("часа", "godz.").Replace("час", "godz.").Replace("мин", "min"),
                "uk" => s.Replace("часа", "год").Replace("час", "год").Replace("мин", "хв"),
                _ => s
            };
        }

        public string LangName(string code) => code.ToLowerInvariant() switch
        {
            "ru" => "Русский",
            "en" => "English",
            "pl" => "Polski",
            "uk" => "Українська",
            _ => "English"
        };

        public string LangCode(string code) => code.ToUpperInvariant();
    }
}
