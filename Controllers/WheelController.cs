using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RecipeSite.Data;
using RecipeSite.Models;
using RecipeSite.Services;

namespace RecipeSite.Controllers
{
    public class WheelController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly MealDbService _mealDbService;
        private readonly SimpleRecipeService _simpleRecipeService;
        private readonly SiteLocalizer _localizer;
        private readonly TextTranslationService _translator;

        public WheelController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            MealDbService mealDbService,
            SimpleRecipeService simpleRecipeService,
            SiteLocalizer localizer,
            TextTranslationService translator)
        {
            _context = context;
            _userManager = userManager;
            _mealDbService = mealDbService;
            _simpleRecipeService = simpleRecipeService;
            _localizer = localizer;
            _translator = translator;
        }

        public async Task<IActionResult> Index()
        {
            var categoriesTask = _mealDbService.GetCategoriesAsync();
            var isLoggedIn = User.Identity != null && User.Identity.IsAuthenticated;
            ViewBag.IsLoggedIn = isLoggedIn;
            ViewBag.SimpleCount = _simpleRecipeService.GetAll().Count;

            if (isLoggedIn)
            {
                var userId = _userManager.GetUserId(User);
                var hasOwnTask = _context.Recipes.AsNoTracking().AnyAsync(r => r.UserId == userId);
                await Task.WhenAll(categoriesTask, hasOwnTask);
                ViewBag.HasOwnRecipes = hasOwnTask.Result;
            }
            else
            {
                await categoriesTask;
            }

            ViewBag.Categories = categoriesTask.Result;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Spin(List<string>? sources)
        {
            var pool = new List<WheelItem>();

            if (sources == null || sources.Count == 0)
            {
                TempData["WheelError"] = _localizer["Wheel.ErrorEmpty"];
                return RedirectToAction("Index");
            }

            var lang = _localizer.Lang;

            if (sources.Contains("own") && User.Identity != null && User.Identity.IsAuthenticated)
            {
                var userId = _userManager.GetUserId(User);
                var myRecipes = await _context.Recipes.AsNoTracking()
                    .Where(r => r.UserId == userId)
                    .ToListAsync();

                foreach (var r in myRecipes)
                {
                    pool.Add(new WheelItem
                    {
                        Title = r.Title,
                        ImageUrl = r.HasImage ? $"/recipe-image/{r.Id}" : r.ImageUrl,
                        LinkUrl = r.SourceUrl,
                        IsInternal = false
                    });
                }
            }

            if (sources.Contains("simple"))
            {
                var picks = _simpleRecipeService.GetAll()
                    .OrderBy(_ => Random.Shared.Next())
                    .Take(16)
                    .Select(r => new WheelItem
                    {
                        Title = r.Title,
                        ImageUrl = r.ImageUrl,
                        LinkUrl = Url.Action("Details", "RecipeBook", new { id = r.Id }),
                        IsInternal = true
                    })
                    .ToList();

                if (lang != "ru" && picks.Count > 0)
                {
                    var translated = await _translator.TranslateBatchAsync(
                        picks.Select(x => x.Title).ToList(), "ru", lang);
                    for (int i = 0; i < picks.Count && i < translated.Count; i++)
                        picks[i].Title = translated[i];
                }

                pool.AddRange(picks);
            }

            var categorySources = sources.Where(s => s != "own" && s != "simple").Distinct().ToList();
            if (categorySources.Count > 0)
            {
                var categoryTasks = categorySources.Select(cat => _mealDbService.GetMealsByCategoryAsync(cat)).ToList();
                var results = await Task.WhenAll(categoryTasks);

                var externalItems = new List<WheelItem>();
                foreach (var meals in results)
                {
                    var randomPicks = meals.OrderBy(_ => Random.Shared.Next()).Take(10);
                    foreach (var m in randomPicks)
                    {
                        externalItems.Add(new WheelItem
                        {
                            Title = m.Title,
                            ImageUrl = m.ImageUrl,
                            LinkUrl = Url.Action("Details", "RecipeBook", new { id = $"meal_{m.Id}" }),
                            IsInternal = true
                        });
                    }
                }

                var selectedExternal = externalItems.OrderBy(_ => Random.Shared.Next()).Take(24).ToList();
                if (lang != "en" && selectedExternal.Count > 0)
                {
                    var translated = await _translator.TranslateBatchAsync(
                        selectedExternal.Select(x => x.Title).ToList(), "en", lang);
                    for (int i = 0; i < selectedExternal.Count && i < translated.Count; i++)
                        selectedExternal[i].Title = translated[i];
                }

                pool.AddRange(selectedExternal);
            }

            if (pool.Count == 0)
            {
                TempData["WheelError"] = _localizer["Wheel.ErrorNoDishes"];
                return RedirectToAction("Index");
            }

            var finalPool = pool.OrderBy(_ => Random.Shared.Next()).Take(24).ToList();
            var winnerIndex = Random.Shared.Next(finalPool.Count);

            ViewBag.Items = finalPool;
            ViewBag.WinnerIndex = winnerIndex;

            return View("Result");
        }
    }
}
