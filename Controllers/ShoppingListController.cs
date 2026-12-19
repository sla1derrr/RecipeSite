using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RecipeSite.Data;
using RecipeSite.Models;
using RecipeSite.Services;

namespace RecipeSite.Controllers
{
    [Authorize]
    [AutoValidateAntiforgeryToken]
    public class ShoppingListController : Controller
    {
        private const int MaxLists = 30;
        private const int MaxItemsPerList = 100;

        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly MealDbService _mealDb;
        private readonly SimpleRecipeService _simpleRecipes;
        private readonly TextTranslationService _translator;
        private readonly SiteLocalizer _localizer;

        public ShoppingListController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            MealDbService mealDb,
            SimpleRecipeService simpleRecipes,
            TextTranslationService translator,
            SiteLocalizer localizer)
        {
            _context = context;
            _userManager = userManager;
            _mealDb = mealDb;
            _simpleRecipes = simpleRecipes;
            _translator = translator;
            _localizer = localizer;
        }

        public async Task<IActionResult> Index(string? query)
        {
            var userId = _userManager.GetUserId(User);
            var lists = await _context.ShoppingLists
                .AsNoTracking()
                .Include(l => l.Items.OrderBy(i => i.Id))
                .Where(l => l.UserId == userId)
                .OrderByDescending(l => l.CreatedAt)
                .ToListAsync();

            query = query?.Trim();
            ViewBag.Query = query;
            if (!string.IsNullOrWhiteSpace(query))
            {
                var found = await SearchMealsAsync(query);
                var lang = _localizer.Lang;
                if (lang != "en" && found.Count > 0)
                {
                    var titles = await _translator.TranslateBatchAsync(
                        found.Select(m => m.Title).ToList(), "en", lang);
                    var displayTitles = new Dictionary<string, string>();
                    for (int i = 0; i < found.Count && i < titles.Count; i++)
                        displayTitles[found[i].Id] = titles[i];
                    ViewBag.ResultTitles = displayTitles;
                }
                ViewBag.Results = found;
            }

            return View(lists);
        }

        [HttpPost]
        public async Task<IActionResult> CreateFromMeal(string? mealId)
        {
            var userId = _userManager.GetUserId(User)!;
            if (string.IsNullOrWhiteSpace(mealId)) return RedirectToAction(nameof(Index));
            if (await ListLimitReached(userId)) return RedirectToAction(nameof(Index));

            MealDbMeal? meal = await _mealDb.GetMealByIdAsync(mealId);
            if (meal == null)
            {
                TempData["Msg"] = _localizer["SL.ErrorFetchMeal"];
                return RedirectToAction(nameof(Index));
            }

            var lang = _localizer.Lang;
            var ingredients = meal.GetIngredients().Take(MaxItemsPerList).ToList();

            var batch = new List<string> { meal.Title };
            foreach (var (ing, meas) in ingredients)
            {
                batch.Add(ing);
                batch.Add(meas);
            }

            var translated = lang == "en"
                ? batch
                : await _translator.TranslateBatchAsync(batch, "en", lang);

            var list = new ShoppingList { UserId = userId, DishName = Clip(translated[0], 100) };
            for (int i = 0; i < ingredients.Count; i++)
            {
                var name = translated[1 + i * 2];
                var amount = translated[2 + i * 2];
                list.Items.Add(new ShoppingItem
                {
                    Name = Clip(name, 100),
                    Amount = string.IsNullOrWhiteSpace(amount) ? null : Clip(amount, 50)
                });
            }

            _context.ShoppingLists.Add(list);
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> CreateFromLocal(string? localId)
        {
            var userId = _userManager.GetUserId(User)!;
            if (string.IsNullOrWhiteSpace(localId)) return RedirectToAction(nameof(Index));
            if (await ListLimitReached(userId)) return RedirectToAction(nameof(Index));

            var recipe = _simpleRecipes.GetById(localId);
            if (recipe == null)
            {
                TempData["Msg"] = _localizer["SL.ErrorFetchMeal"];
                return RedirectToAction(nameof(Index));
            }

            var rawItems = recipe.Ingredients
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => s.TrimEnd('.'))
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Take(MaxItemsPerList)
                .ToList();

            var lang = _localizer.Lang;
            var batch = new List<string> { recipe.Title };
            batch.AddRange(rawItems);

            var translated = lang == "ru"
                ? batch
                : await _translator.TranslateBatchAsync(batch, "ru", lang);

            var list = new ShoppingList { UserId = userId, DishName = Clip(translated[0], 100) };
            for (int i = 1; i < translated.Count; i++)
            {
                list.Items.Add(new ShoppingItem { Name = Clip(translated[i], 100) });
            }

            _context.ShoppingLists.Add(list);
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> CreateEmpty(string? dishName)
        {
            var userId = _userManager.GetUserId(User)!;
            dishName = dishName?.Trim();
            if (string.IsNullOrWhiteSpace(dishName)) return RedirectToAction(nameof(Index));
            if (await ListLimitReached(userId)) return RedirectToAction(nameof(Index));

            _context.ShoppingLists.Add(new ShoppingList { UserId = userId, DishName = Clip(dishName, 100) });
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> AddItem(int listId, string? name, string? amount)
        {
            var userId = _userManager.GetUserId(User);
            var list = await _context.ShoppingLists
                .Include(l => l.Items)
                .FirstOrDefaultAsync(l => l.Id == listId && l.UserId == userId);
            if (list == null) return NotFound();

            name = name?.Trim();
            if (!string.IsNullOrWhiteSpace(name) && list.Items.Count < MaxItemsPerList)
            {
                amount = string.IsNullOrWhiteSpace(amount) ? null : amount.Trim();
                list.Items.Add(new ShoppingItem
                {
                    Name = Clip(name, 100),
                    Amount = string.IsNullOrWhiteSpace(amount) ? null : Clip(amount, 50)
                });
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Toggle(int id, bool isChecked)
        {
            var userId = _userManager.GetUserId(User);
            var item = await _context.ShoppingItems
                .Include(i => i.ShoppingList)
                .FirstOrDefaultAsync(i => i.Id == id && i.ShoppingList!.UserId == userId);
            if (item == null) return NotFound();

            item.IsChecked = isChecked;
            await _context.SaveChangesAsync();
            return Ok();
        }

        [HttpPost]
        public async Task<IActionResult> DeleteItem(int id)
        {
            var userId = _userManager.GetUserId(User);
            var item = await _context.ShoppingItems
                .Include(i => i.ShoppingList)
                .FirstOrDefaultAsync(i => i.Id == id && i.ShoppingList!.UserId == userId);
            if (item == null) return NotFound();

            _context.ShoppingItems.Remove(item);
            await _context.SaveChangesAsync();
            return Ok();
        }

        [HttpPost]
        public async Task<IActionResult> DeleteList(int id)
        {
            var userId = _userManager.GetUserId(User);
            var list = await _context.ShoppingLists.FirstOrDefaultAsync(l => l.Id == id && l.UserId == userId);
            if (list != null)
            {
                _context.ShoppingLists.Remove(list);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
        }

        private async Task<List<MealDbMeal>> SearchMealsAsync(string query)
        {
            var terms = new List<string> { query };
            var english = IngredientTranslator.ToEnglish(query);
            if (!english.Equals(query, StringComparison.OrdinalIgnoreCase)) terms.Add(english);

            var tasks = terms.Select(t => _mealDb.SearchMealsAsync(t)).ToList();
            var responses = await Task.WhenAll(tasks);

            return responses.SelectMany(r => r)
                .GroupBy(m => m.Id)
                .Select(g => g.First())
                .Take(12)
                .ToList();
        }

        private async Task<bool> ListLimitReached(string userId)
        {
            if (await _context.ShoppingLists.CountAsync(l => l.UserId == userId) < MaxLists) return false;
            TempData["Msg"] = _localizer.Format("SL.ErrorLimit", MaxLists);
            return true;
        }

        private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];
    }
}
