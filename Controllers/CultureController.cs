using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using RecipeSite.Services;

namespace RecipeSite.Controllers
{
    public class CultureController : Controller
    {
        [HttpGet]
        [HttpPost]
        public IActionResult SetLanguage(string culture, string? returnUrl)
        {
            var normalized = (culture ?? "en").Trim().ToLowerInvariant();
            if (!SiteLocalizer.SupportedLanguages.Contains(normalized))
            {
                normalized = "en";
            }

            Response.Cookies.Append(
                CookieRequestCultureProvider.DefaultCookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(normalized)),
                new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                    Path = "/"
                }
            );

            var target = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : "/";

            return LocalRedirect(target);
        }
    }
}
