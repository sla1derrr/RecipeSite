using Microsoft.AspNetCore.Mvc;
using RecipeSite.Models;
using RecipeSite.Services;

namespace RecipeSite.Controllers
{
    public class RecipeBookController : Controller
    {
        private readonly MealDbService _mealDbService;
        private readonly SpoonacularService _spoonacularService;
        private readonly EdamamService _edamamService;
        private readonly SimpleRecipeService _simpleRecipeService;
        private readonly SiteLocalizer _localizer;
        private readonly TextTranslationService _translator;

        public RecipeBookController(
            MealDbService mealDbService,
            SpoonacularService spoonacularService,
            EdamamService edamamService,
            SimpleRecipeService simpleRecipeService,
            SiteLocalizer localizer,
            TextTranslationService translator)
        {
            _mealDbService = mealDbService;
            _spoonacularService = spoonacularService;
            _edamamService = edamamService;
            _simpleRecipeService = simpleRecipeService;
            _localizer = localizer;
            _translator = translator;
        }

        public async Task<IActionResult> Index(string? category, string? search, string? ingredient)
        {
            var categories = await _mealDbService.GetCategoriesAsync();
            ViewBag.Categories = categories;
            ViewBag.SimpleCount = _simpleRecipeService.GetAll().Count;
            ViewBag.SelectedCategory = category;
            ViewBag.SearchQuery = search?.Trim();
            ViewBag.IngredientQuery = ingredient?.Trim();

            var allRecipes = new List<CatalogRecipe>();
            var lang = _localizer.Lang;

            if (!string.IsNullOrWhiteSpace(ingredient))
            {
                var q = ingredient.Trim();
                var englishIngredient = IngredientTranslator.ToEnglish(q);
                var russianIngredient = IngredientTranslator.TryTranslateFromEnglish(englishIngredient, "ru") ?? q;

                var localMatches = _simpleRecipeService.GetAll()
                    .Where(r => r.Ingredients.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                r.Ingredients.Contains(russianIngredient, StringComparison.OrdinalIgnoreCase))
                    .Select(r => new CatalogRecipe
                    {
                        Id = r.Id,
                        Source = "local",
                        Title = r.Title,
                        ImageUrl = r.ImageUrl,
                        Category = "Простые домашние",
                        SubCategory = r.SubCategory,
                        TimeEstimate = r.TimeEstimate
                    });

                allRecipes.AddRange(localMatches);

                var meals = await _mealDbService.GetMealsByIngredientAsync(englishIngredient);
                allRecipes.AddRange(meals.Select(m => new CatalogRecipe
                {
                    Id = $"meal_{m.Id}",
                    Source = "meal",
                    Title = m.Title,
                    ImageUrl = m.ImageUrl,
                    Category = m.Category
                }));
            }
            else if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                var englishQ = IngredientTranslator.ToEnglish(q);
                var russianQ = IngredientTranslator.TryTranslateFromEnglish(englishQ, "ru") ?? q;
                var searchTerm = !englishQ.Equals(q, StringComparison.OrdinalIgnoreCase) ? englishQ : q;

                var mealTask = _mealDbService.SearchMealsAsync(searchTerm);
                var spoonTask = _spoonacularService.SearchAsync(searchTerm);
                var edamamTask = _edamamService.SearchAsync(searchTerm);

                await Task.WhenAll(mealTask, spoonTask, edamamTask);

                // Match local home-style recipes by title, subcategory, or ingredients
                var localMatches = _simpleRecipeService.GetAll()
                    .Where(r => r.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                r.Ingredients.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                r.Title.Contains(russianQ, StringComparison.OrdinalIgnoreCase) ||
                                r.Ingredients.Contains(russianQ, StringComparison.OrdinalIgnoreCase))
                    .Select(r => new CatalogRecipe
                    {
                        Id = r.Id,
                        Source = "local",
                        Title = r.Title,
                        ImageUrl = r.ImageUrl,
                        Category = "Простые домашние",
                        SubCategory = r.SubCategory,
                        TimeEstimate = r.TimeEstimate
                    });

                allRecipes.AddRange(localMatches);
                allRecipes.AddRange(mealTask.Result.Select(m => new CatalogRecipe
                {
                    Id = $"meal_{m.Id}",
                    Source = "meal",
                    Title = m.Title,
                    ImageUrl = m.ImageUrl,
                    Category = m.Category
                }));
                allRecipes.AddRange(spoonTask.Result);
                allRecipes.AddRange(edamamTask.Result);
            }
            else if (category == "Простые домашние")
            {
                allRecipes.AddRange(_simpleRecipeService.ToCatalogRecipes());
                ViewBag.SelectedCategory = "Простые домашние";
                ViewBag.LocalSubCategories = _simpleRecipeService.GetSubCategories();
            }
            else if (!string.IsNullOrWhiteSpace(category))
            {
                var meals = await _mealDbService.GetMealsByCategoryAsync(category);
                allRecipes.AddRange(meals.Select(m => new CatalogRecipe
                {
                    Id = $"meal_{m.Id}",
                    Source = "meal",
                    Title = m.Title,
                    ImageUrl = m.ImageUrl,
                    Category = m.Category ?? category
                }));
                ViewBag.SelectedCategory = category;
            }
            else
            {
                var defaultCategory = categories.FirstOrDefault() ?? "Beef";
                var meals = await _mealDbService.GetMealsByCategoryAsync(defaultCategory);
                allRecipes.AddRange(meals.Select(m => new CatalogRecipe
                {
                    Id = $"meal_{m.Id}",
                    Source = "meal",
                    Title = m.Title,
                    ImageUrl = m.ImageUrl,
                    Category = m.Category ?? defaultCategory
                }));
                ViewBag.SelectedCategory = defaultCategory;
            }

            // Fast batched translation of visible titles when source language differs from UI language
            await TranslateCatalogTitlesAsync(allRecipes, lang);

            return View(allRecipes);
        }

        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            var lang = _localizer.Lang;

            if (id.StartsWith("local_"))
            {
                var raw = _simpleRecipeService.GetById(id);
                if (raw == null) return NotFound();

                var recipe = new SimpleRecipe
                {
                    Id = raw.Id,
                    Title = raw.Title,
                    SubCategory = raw.SubCategory,
                    TimeEstimate = raw.TimeEstimate,
                    Ingredients = raw.Ingredients,
                    Steps = raw.Steps,
                    ImageUrl = raw.ImageUrl
                };

                if (lang != "ru")
                {
                    var parts = await _translator.TranslateBatchAsync(
                        new[] { recipe.Title, recipe.Ingredients, recipe.Steps }, "ru", lang);
                    if (parts.Count == 3)
                    {
                        recipe.Title = parts[0];
                        recipe.Ingredients = parts[1];
                        recipe.Steps = parts[2];
                    }
                }

                ViewBag.Source = "local";
                return View("Details_Local", recipe);
            }

            if (id.StartsWith("meal_"))
            {
                var realId = id["meal_".Length..];
                var raw = await _mealDbService.GetMealByIdAsync(realId);
                if (raw == null) return NotFound();

                var rawIngredients = raw.GetIngredients();
                string title = raw.Title;
                string? instructions = raw.Instructions;
                var localizedIngredients = new List<(string Ingredient, string Measure)>(rawIngredients.Count);

                if (lang != "en")
                {
                    var toTranslate = new List<string> { raw.Title, raw.Instructions ?? string.Empty };
                    foreach (var (ing, meas) in rawIngredients)
                    {
                        toTranslate.Add(ing);
                        toTranslate.Add(meas);
                    }

                    var translated = await _translator.TranslateBatchAsync(toTranslate, "en", lang);
                    title = translated[0];
                    instructions = translated[1];
                    for (int i = 0; i < rawIngredients.Count; i++)
                    {
                        localizedIngredients.Add((translated[2 + i * 2], translated[3 + i * 2]));
                    }
                }
                else
                {
                    localizedIngredients.AddRange(rawIngredients);
                }

                ViewBag.Source = "meal";
                ViewBag.DisplayTitle = title;
                ViewBag.DisplayInstructions = instructions;
                ViewBag.DisplayIngredients = localizedIngredients;
                return View("Details_Meal", raw);
            }

            if (id.StartsWith("spoon_"))
            {
                var realId = id["spoon_".Length..];
                var recipe = await _spoonacularService.GetByIdAsync(realId);
                if (recipe == null) return NotFound();

                string title = recipe.Title;
                var ingredients = recipe.ExtendedIngredients?.Select(i => i.Original).ToList() ?? new List<string>();
                string? instructions = recipe.Instructions;

                if (lang != "en")
                {
                    var batch = new List<string> { title, instructions ?? string.Empty };
                    batch.AddRange(ingredients);
                    var translated = await _translator.TranslateBatchAsync(batch, "en", lang);
                    title = translated[0];
                    instructions = translated[1];
                    ingredients = translated.Skip(2).ToList();
                }

                ViewBag.Source = "spoon";
                ViewBag.DisplayTitle = title;
                ViewBag.DisplayInstructions = instructions;
                ViewBag.DisplayIngredients = ingredients;
                return View("Details_Spoonacular", recipe);
            }

            if (id.StartsWith("edamam_"))
            {
                var realId = id["edamam_".Length..];
                var recipe = await _edamamService.GetByIdAsync(realId);
                if (recipe == null) return NotFound();

                string title = recipe.Label;
                var ingredients = recipe.IngredientLines ?? new List<string>();

                if (lang != "en")
                {
                    var batch = new List<string> { title };
                    batch.AddRange(ingredients);
                    var translated = await _translator.TranslateBatchAsync(batch, "en", lang);
                    title = translated[0];
                    ingredients = translated.Skip(1).ToList();
                }

                ViewBag.Source = "edamam";
                ViewBag.DisplayTitle = title;
                ViewBag.DisplayIngredients = ingredients;
                return View("Details_Edamam", recipe);
            }

            return NotFound();
        }

        private async Task TranslateCatalogTitlesAsync(List<CatalogRecipe> recipes, string targetLang)
        {
            if (recipes.Count == 0) return;

            var localRecipes = recipes.Where(r => r.Source == "local").ToList();
            var externalRecipes = recipes.Where(r => r.Source != "local").ToList();

            var tasks = new List<Task>();

            if (localRecipes.Count > 0 && targetLang != "ru")
            {
                tasks.Add(Task.Run(async () =>
                {
                    var titles = await _translator.TranslateBatchAsync(
                        localRecipes.Select(r => r.Title).ToList(), "ru", targetLang);
                    for (int i = 0; i < localRecipes.Count && i < titles.Count; i++)
                        localRecipes[i].Title = titles[i];
                }));
            }

            if (externalRecipes.Count > 0 && targetLang != "en")
            {
                tasks.Add(Task.Run(async () =>
                {
                    var titles = await _translator.TranslateBatchAsync(
                        externalRecipes.Select(r => r.Title).ToList(), "en", targetLang);
                    for (int i = 0; i < externalRecipes.Count && i < titles.Count; i++)
                        externalRecipes[i].Title = titles[i];
                }));
            }

            if (tasks.Count > 0)
                await Task.WhenAll(tasks);
        }
    }
}
