using System.Text.Json;
using RecipeSite.Models;

namespace RecipeSite.Services
{
    // Читает локальные рецепты "Простые домашние" из wwwroot/data/simple-recipes.json
    public class SimpleRecipeService
    {
        private static readonly string[] PreferredOrder =
        {
            "Быстрые", "Завтраки", "Обеды", "Ужины", "Салаты", "Закуски", "Десерты", "Напитки"
        };

        private readonly List<SimpleRecipe> _recipes;

        public SimpleRecipeService(IWebHostEnvironment env)
        {
            var path = Path.Combine(env.WebRootPath ?? "wwwroot", "data", "simple-recipes.json");
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };
                _recipes = JsonSerializer.Deserialize<List<SimpleRecipe>>(json, options) ?? new List<SimpleRecipe>();
            }
            else
            {
                _recipes = new List<SimpleRecipe>();
            }
        }

        public List<SimpleRecipe> GetAll() => _recipes;

        public SimpleRecipe? GetById(string id) => _recipes.FirstOrDefault(r => r.Id == id);

        public List<string> GetSubCategories()
        {
            var present = _recipes
                .Select(r => r.SubCategory)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return present
                .OrderBy(s =>
                {
                    var idx = Array.FindIndex(PreferredOrder, p => p.Equals(s, StringComparison.OrdinalIgnoreCase));
                    return idx >= 0 ? idx : 999;
                })
                .ThenBy(s => s)
                .ToList();
        }

        public List<CatalogRecipe> ToCatalogRecipes()
        {
            return _recipes.Select(r => new CatalogRecipe
            {
                Id = r.Id,
                Source = "local",
                Title = r.Title,
                ImageUrl = r.ImageUrl,
                Category = "Простые домашние",
                SubCategory = r.SubCategory,
                TimeEstimate = r.TimeEstimate
            }).ToList();
        }
    }
}
