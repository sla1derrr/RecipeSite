using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RecipeSite.Data;
using RecipeSite.Models;
using RecipeSite.Services;

namespace RecipeSite.Controllers;

public record HomeCategory(string Key, string Title);
public record HomeDishCard(string Id, string Title, string ImageUrl, string Category);

public class HomeController : Controller
{
    private static readonly string[] FeaturedCategories =
        { "Pasta", "Chicken", "Seafood", "Dessert", "Breakfast", "Vegetarian" };

    private readonly ILogger<HomeController> _logger;
    private readonly MealDbService _mealDbService;
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMemoryCache _cache;
    private readonly SiteLocalizer _localizer;
    private readonly TextTranslationService _translator;

    public HomeController(
        ILogger<HomeController> logger,
        MealDbService mealDbService,
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IMemoryCache cache,
        SiteLocalizer localizer,
        TextTranslationService translator)
    {
        _logger = logger;
        _mealDbService = mealDbService;
        _context = context;
        _userManager = userManager;
        _cache = cache;
        _localizer = localizer;
        _translator = translator;
    }

    public async Task<IActionResult> Index()
    {
        var categoriesTask = SafeGetCategoriesAsync();
        var userContextTask = LoadUserAndFriendContextAsync();
        var featuredRawTask = GetFeaturedMealsRawAsync();

        await Task.WhenAll(categoriesTask, userContextTask, featuredRawTask);
        var categories = categoriesTask.Result;

        ViewBag.QuickCategories = categories
            .Take(8)
            .Select(c => new HomeCategory(c, _localizer.Category(c)))
            .ToList();

        var daily = await GetDailyMealAsync(categories);
        var rawFeatured = featuredRawTask.Result
            .Where(m => daily == null || m.Id != daily.Id)
            .Take(6)
            .ToList();

        // Batch-translate DailyMeal + 6 curated dish titles in ONE cached pass
        var lang = _localizer.Lang;
        var titlesToTranslate = new List<string>();
        if (daily != null) titlesToTranslate.Add(daily.Title);
        titlesToTranslate.AddRange(rawFeatured.Select(f => f.Title));

        var translatedTitles = lang == "en"
            ? titlesToTranslate
            : await _translator.TranslateBatchAsync(titlesToTranslate, "en", lang);

        int offset = 0;
        if (daily != null)
        {
            ViewBag.DailyMeal = daily;
            ViewBag.DailyMealTitle = translatedTitles.Count > 0 ? translatedTitles[0] : daily.Title;
            ViewBag.DailyMealCategory = _localizer.Category(daily.Category);
            ViewBag.DailyMealArea = _localizer.Area(daily.Area);
            ViewBag.DailyIngredientCount = daily.GetIngredients().Count;
            offset = 1;
        }

        var featuredCards = new List<HomeDishCard>(rawFeatured.Count);
        for (int i = 0; i < rawFeatured.Count; i++)
        {
            var m = rawFeatured[i];
            var title = (offset + i < translatedTitles.Count) ? translatedTitles[offset + i] : m.Title;
            featuredCards.Add(new HomeDishCard(
                $"meal_{m.Id}",
                title,
                m.ImageUrl ?? string.Empty,
                _localizer.Category(m.Category)));
        }
        ViewBag.FeaturedDishes = featuredCards;

        return View();
    }

    private async Task<List<string>> SafeGetCategoriesAsync()
    {
        try { return await _mealDbService.GetCategoriesAsync(); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load categories");
            return new List<string>();
        }
    }

    private async Task LoadUserAndFriendContextAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            ViewBag.FriendState = "guest";
            return;
        }

        var myId = _userManager.GetUserId(User)!;

        // Compact personal snapshot + accepted friend IDs
        var myRecipesCount = await _context.Recipes.AsNoTracking().CountAsync(r => r.UserId == myId);
        var myListsCount = await _context.ShoppingLists.AsNoTracking().CountAsync(l => l.UserId == myId);
        var friendIds = await _context.Friendships
            .AsNoTracking()
            .Where(f => f.Status == FriendshipStatus.Accepted &&
                        (f.RequesterId == myId || f.AddresseeId == myId))
            .Select(f => f.RequesterId == myId ? f.AddresseeId : f.RequesterId)
            .ToListAsync();

        ViewBag.MyRecipesCount = myRecipesCount;
        ViewBag.MyListsCount = myListsCount;
        ViewBag.MyFriendsCount = friendIds.Count;

        if (friendIds.Count == 0)
        {
            ViewBag.FriendState = "nofriends";
            return;
        }

        var recipe = await _context.Recipes
            .AsNoTracking()
            .Where(r => r.UserId != null && friendIds.Contains(r.UserId))
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync();

        if (recipe == null)
        {
            ViewBag.FriendState = "norecipes";
            return;
        }

        ViewBag.FriendState = "ok";
        ViewBag.FriendRecipe = recipe;
        ViewBag.FriendUser = await _context.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == recipe.UserId);
    }

    /// <summary>Deterministic daily dish with full details (cuisine & ingredient count), cached 24h.</summary>
    private async Task<MealDbMeal?> GetDailyMealAsync(List<string> categories)
    {
        var today = DateTime.UtcNow.Date;
        var key = "daily-meal-full-" + today.ToString("yyyyMMdd");
        if (_cache.TryGetValue(key, out MealDbMeal? cached)) return cached;

        try
        {
            if (categories.Count == 0) return null;

            var seed = today.Year * 1000 + today.DayOfYear;
            var category = categories[seed % categories.Count];
            var meals = await _mealDbService.GetMealsByCategoryAsync(category);
            if (meals.Count == 0) return null;

            var pick = meals[(seed / 7) % meals.Count];
            var full = await _mealDbService.GetMealByIdAsync(pick.Id) ?? pick;
            full.Category ??= category;

            _cache.Set(key, full, TimeSpan.FromHours(24));
            return full;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load daily meal");
            return null;
        }
    }

    /// <summary>Curated daily selection of 6 appetizing dishes from distinct categories, cached 12h.</summary>
    private async Task<List<MealDbMeal>> GetFeaturedMealsRawAsync()
    {
        var today = DateTime.UtcNow.Date;
        var key = "featured-meals-" + today.ToString("yyyyMMdd");
        if (_cache.TryGetValue(key, out List<MealDbMeal>? cached) && cached is { Count: > 0 })
            return cached;

        try
        {
            var tasks = FeaturedCategories.Select(async cat =>
            {
                var meals = await _mealDbService.GetMealsByCategoryAsync(cat);
                return (Category: cat, Meals: meals);
            }).ToList();

            var buckets = await Task.WhenAll(tasks);
            var seed = today.Year * 100 + today.DayOfYear;
            var picks = new List<MealDbMeal>();

            foreach (var (cat, meals) in buckets)
            {
                var withPhotos = meals.Where(m => !string.IsNullOrEmpty(m.ImageUrl)).ToList();
                if (withPhotos.Count == 0) continue;
                var chosen = withPhotos[(seed + picks.Count * 13) % withPhotos.Count];
                picks.Add(new MealDbMeal
                {
                    Id = chosen.Id,
                    Title = chosen.Title,
                    ImageUrl = chosen.ImageUrl,
                    Category = cat
                });
            }

            if (picks.Count > 0)
                _cache.Set(key, picks, TimeSpan.FromHours(12));

            return picks;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load featured meals");
            return new List<MealDbMeal>();
        }
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
