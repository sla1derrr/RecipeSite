namespace RecipeSite.Services
{
    public class CatalogRecipe
    {
        public string Id { get; set; } = "";
        public string Source { get; set; } = "";     // "local" | "meal" | "spoon" | "edamam"
        public string Title { get; set; } = "";
        public string? ImageUrl { get; set; }
        public string? Category { get; set; }
        public string? SubCategory { get; set; }
        public string? TimeEstimate { get; set; }
    }
}
