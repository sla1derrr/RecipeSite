using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RecipeSite.Data;
using RecipeSite.Models;

namespace RecipeSite.Controllers
{
    public class RecipesController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        private const long MaxImageBytes = 2 * 1024 * 1024; // 2 MB
        private static readonly string[] AllowedImageTypes =
        {
            "image/jpeg", "image/png", "image/webp", "image/gif"
        };

        public RecipesController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public static readonly string[] Categories = new[]
        {
            "Завтраки", "Супы", "Вторые", "Сладкое", "Закуски", "Салаты"
        };

        [Authorize]
        public async Task<IActionResult> MyRecipes()
        {
            var userId = _userManager.GetUserId(User);
            var myRecipes = await _context.Recipes
                .AsNoTracking()
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            ViewBag.Categories = Categories;
            return View(myRecipes);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> AddRecipe(string title, string category, string? sourceUrl, IFormFile? image)
        {
            var userId = _userManager.GetUserId(User);
            var recipe = new Recipe
            {
                Title = title,
                Category = category,
                SourceUrl = sourceUrl,
                UserId = userId,
                ImageUrl = null
            };

            _context.Recipes.Add(recipe);
            await _context.SaveChangesAsync();

            if (image != null && image.Length > 0 && image.Length <= MaxImageBytes
                && AllowedImageTypes.Contains(image.ContentType))
            {
                using var ms = new MemoryStream();
                await image.CopyToAsync(ms);

                _context.RecipeImages.Add(new RecipeImage
                {
                    RecipeId = recipe.Id,
                    Data = ms.ToArray(),
                    ContentType = image.ContentType
                });
                recipe.HasImage = true;
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("MyRecipes");
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> DeleteRecipe(int id)
        {
            var userId = _userManager.GetUserId(User);
            var recipe = await _context.Recipes.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId);

            if (recipe != null)
            {
                _context.Recipes.Remove(recipe);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("MyRecipes");
        }
    }
}
