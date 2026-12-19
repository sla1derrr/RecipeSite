using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;

namespace RecipeSite.Services
{
    public class MealDbMeal
    {
        [JsonPropertyName("idMeal")]
        public string Id { get; set; } = "";

        [JsonPropertyName("strMeal")]
        public string Title { get; set; } = "";

        [JsonPropertyName("strCategory")]
        public string? Category { get; set; }

        [JsonPropertyName("strArea")]
        public string? Area { get; set; }

        [JsonPropertyName("strInstructions")]
        public string? Instructions { get; set; }

        [JsonPropertyName("strMealThumb")]
        public string? ImageUrl { get; set; }

        [JsonPropertyName("strTags")]
        public string? Tags { get; set; }

        [JsonPropertyName("strYoutube")]
        public string? YoutubeUrl { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }

        public List<(string Ingredient, string Measure)> GetIngredients()
        {
            var list = new List<(string, string)>();
            if (Extra == null) return list;

            for (int i = 1; i <= 20; i++)
            {
                if (Extra.TryGetValue($"strIngredient{i}", out var ingEl) &&
                    Extra.TryGetValue($"strMeasure{i}", out var measEl))
                {
                    var ing = ingEl.ValueKind == JsonValueKind.String ? ingEl.GetString() : null;
                    var meas = measEl.ValueKind == JsonValueKind.String ? measEl.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(ing))
                    {
                        list.Add((ing!.Trim(), meas?.Trim() ?? ""));
                    }
                }
            }
            return list;
        }
    }

    public class MealDbResponse
    {
        [JsonPropertyName("meals")]
        public List<MealDbMeal>? Meals { get; set; }
    }

    public class MealDbCategory
    {
        [JsonPropertyName("strCategory")]
        public string Name { get; set; } = "";
    }

    public class MealDbCategoryResponse
    {
        [JsonPropertyName("meals")]
        public List<MealDbCategory>? Categories { get; set; }
    }

    public class MealDbService
    {
        private readonly HttpClient _httpClient;
        private readonly IMemoryCache _cache;
        private const string BaseUrl = "https://www.themealdb.com/api/json/v1/1";

        private static readonly List<string> FallbackCategories = new()
        {
            "Beef", "Breakfast", "Chicken", "Dessert", "Goat", "Lamb",
            "Miscellaneous", "Pasta", "Pork", "Seafood", "Side", "Starter", "Vegan", "Vegetarian"
        };

        public MealDbService(HttpClient httpClient, IMemoryCache cache)
        {
            _httpClient = httpClient;
            _httpClient.Timeout = TimeSpan.FromSeconds(5);
            _cache = cache;
        }

        public async Task<List<string>> GetCategoriesAsync()
        {
            const string cacheKey = "mealdb:categories";
            if (_cache.TryGetValue(cacheKey, out List<string>? cached) && cached is { Count: > 0 })
                return cached;

            try
            {
                var response = await _httpClient.GetFromJsonAsync<MealDbCategoryResponse>($"{BaseUrl}/list.php?c=list");
                var list = response?.Categories?.Select(c => c.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
                if (list is { Count: > 0 })
                {
                    _cache.Set(cacheKey, list, TimeSpan.FromHours(12));
                    return list;
                }
            }
            catch
            {
                // fallback below
            }

            return FallbackCategories;
        }

        public async Task<List<MealDbMeal>> GetMealsByCategoryAsync(string category)
        {
            var cacheKey = $"mealdb:cat:{category.ToLowerInvariant()}";
            if (_cache.TryGetValue(cacheKey, out List<MealDbMeal>? cached) && cached != null)
                return cached;

            try
            {
                var response = await _httpClient.GetFromJsonAsync<MealDbResponse>($"{BaseUrl}/filter.php?c={Uri.EscapeDataString(category)}");
                var meals = response?.Meals ?? new List<MealDbMeal>();
                if (meals.Count > 0)
                    _cache.Set(cacheKey, meals, TimeSpan.FromMinutes(30));
                return meals;
            }
            catch
            {
                return new List<MealDbMeal>();
            }
        }

        public async Task<List<MealDbMeal>> SearchMealsAsync(string query)
        {
            var cacheKey = $"mealdb:search:{query.Trim().ToLowerInvariant()}";
            if (_cache.TryGetValue(cacheKey, out List<MealDbMeal>? cached) && cached != null)
                return cached;

            try
            {
                var response = await _httpClient.GetFromJsonAsync<MealDbResponse>($"{BaseUrl}/search.php?s={Uri.EscapeDataString(query)}");
                var meals = response?.Meals ?? new List<MealDbMeal>();
                _cache.Set(cacheKey, meals, TimeSpan.FromMinutes(15));
                return meals;
            }
            catch
            {
                return new List<MealDbMeal>();
            }
        }

        public async Task<List<MealDbMeal>> GetMealsByIngredientAsync(string ingredient)
        {
            var cacheKey = $"mealdb:ing:{ingredient.Trim().ToLowerInvariant()}";
            if (_cache.TryGetValue(cacheKey, out List<MealDbMeal>? cached) && cached != null)
                return cached;

            try
            {
                var response = await _httpClient.GetFromJsonAsync<MealDbResponse>($"{BaseUrl}/filter.php?i={Uri.EscapeDataString(ingredient)}");
                var meals = response?.Meals ?? new List<MealDbMeal>();
                _cache.Set(cacheKey, meals, TimeSpan.FromMinutes(15));
                return meals;
            }
            catch
            {
                return new List<MealDbMeal>();
            }
        }

        public async Task<MealDbMeal?> GetMealByIdAsync(string id)
        {
            var cacheKey = $"mealdb:id:{id}";
            if (_cache.TryGetValue(cacheKey, out MealDbMeal? cached) && cached != null)
                return cached;

            try
            {
                var response = await _httpClient.GetFromJsonAsync<MealDbResponse>($"{BaseUrl}/lookup.php?i={Uri.EscapeDataString(id)}");
                var meal = response?.Meals?.FirstOrDefault();
                if (meal != null)
                    _cache.Set(cacheKey, meal, TimeSpan.FromHours(2));
                return meal;
            }
            catch
            {
                return null;
            }
        }

        public async Task<MealDbMeal?> GetRandomMealAsync()
        {
            try
            {
                var response = await _httpClient.GetFromJsonAsync<MealDbResponse>($"{BaseUrl}/random.php");
                return response?.Meals?.FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }
    }
}
