namespace RecipeSite.Services
{
    /// <summary>
    /// Fast zero-latency multilingual ingredient dictionary supporting RU, UK, PL and EN.
    /// Converts user ingredient queries to English for TheMealDB and translates common
    /// English ingredients directly into the target UI language without network calls.
    /// </summary>
    public static class IngredientTranslator
    {
        private static readonly Dictionary<string, string> ToEnglishMap = new(StringComparer.OrdinalIgnoreCase)
        {
            // Vegetables — RU / UK / PL
            { "помидор", "tomato" }, { "помидоры", "tomato" }, { "томат", "tomato" }, { "томаты", "tomato" },
            { "помідор", "tomato" }, { "помідори", "tomato" }, { "pomidor", "tomato" }, { "pomidory", "tomato" },
            { "картошка", "potato" }, { "картофель", "potato" }, { "картофеля", "potato" },
            { "картопля", "potato" }, { "ziemniak", "potato" }, { "ziemniaki", "potato" },
            { "лук", "onion" }, { "лука", "onion" }, { "цибуля", "onion" }, { "cebula", "onion" },
            { "чеснок", "garlic" }, { "чеснока", "garlic" }, { "часник", "garlic" }, { "czosnek", "garlic" },
            { "морковь", "carrot" }, { "моркови", "carrot" }, { "морква", "carrot" }, { "marchew", "carrot" }, { "marchewka", "carrot" },
            { "огурец", "cucumber" }, { "огурцы", "cucumber" }, { "огірок", "cucumber" }, { "огірки", "cucumber" }, { "ogórek", "cucumber" }, { "ogórki", "cucumber" },
            { "перец", "pepper" }, { "перца", "pepper" }, { "перець", "pepper" }, { "pieprz", "pepper" },
            { "болгарский перец", "bell pepper" }, { "солодкий перець", "bell pepper" }, { "papryka", "bell pepper" },
            { "капуста", "cabbage" }, { "капусты", "cabbage" }, { "kapusta", "cabbage" },
            { "брокколи", "broccoli" }, { "броколі", "broccoli" }, { "brokuł", "broccoli" }, { "brokuły", "broccoli" },
            { "кабачок", "zucchini" }, { "кабачки", "zucchini" }, { "cukinia", "zucchini" },
            { "баклажан", "eggplant" }, { "баклажаны", "eggplant" }, { "баклажани", "eggplant" }, { "bakłażan", "eggplant" },
            { "тыква", "pumpkin" }, { "тыквы", "pumpkin" }, { "гарбуз", "pumpkin" }, { "dynia", "pumpkin" },
            { "шпинат", "spinach" }, { "szpinak", "spinach" },
            { "салат", "lettuce" }, { "sałata", "lettuce" },
            { "грибы", "mushroom" }, { "гриб", "mushroom" }, { "гриби", "mushroom" }, { "grzyby", "mushroom" }, { "pieczarki", "mushroom" },
            { "кукуруза", "corn" }, { "кукурудза", "corn" }, { "kukurydza", "corn" },
            { "горох", "peas" }, { "groszek", "peas" },
            { "фасоль", "beans" }, { "квасоля", "beans" }, { "fasola", "beans" },
            { "чечевица", "lentils" }, { "сочевиця", "lentils" }, { "soczewica", "lentils" },
            { "авокадо", "avocado" }, { "awokado", "avocado" },
            { "свекла", "beetroot" }, { "буряк", "beetroot" }, { "burak", "beetroot" },

            // Meat & Fish
            { "курица", "chicken" }, { "курицы", "chicken" }, { "курка", "chicken" }, { "kurczak", "chicken" },
            { "куриное филе", "chicken breast" }, { "куряче філе", "chicken breast" }, { "pierś z kurczaka", "chicken breast" },
            { "говядина", "beef" }, { "говядины", "beef" }, { "яловичина", "beef" }, { "wołowina", "beef" },
            { "свинина", "pork" }, { "свинины", "pork" }, { "wieprzowina", "pork" },
            { "баранина", "lamb" }, { "jagnięcina", "lamb" },
            { "индейка", "turkey" }, { "індичка", "turkey" }, { "indyk", "turkey" },
            { "фарш", "mince" }, { "mięso mielone", "mince" },
            { "бекон", "bacon" }, { "boczek", "bacon" },
            { "рыба", "fish" }, { "риба", "fish" }, { "ryba", "fish" },
            { "лосось", "salmon" }, { "łosoś", "salmon" },
            { "тунец", "tuna" }, { "тунець", "tuna" }, { "tuńczyk", "tuna" },
            { "креветки", "shrimp" }, { "креветка", "shrimp" }, { "krewetki", "shrimp" },

            // Dairy & Eggs
            { "яйцо", "egg" }, { "яйца", "egg" }, { "яйце", "egg" }, { "яйця", "egg" }, { "jajko", "egg" }, { "jajka", "egg" },
            { "молоко", "milk" }, { "mleko", "milk" },
            { "сыр", "cheese" }, { "сыра", "cheese" }, { "сир", "cheese" }, { "ser", "cheese" },
            { "масло", "butter" }, { "сливочное масло", "butter" }, { "вершкове масло", "butter" }, { "masło", "butter" },
            { "сливки", "cream" }, { "вершки", "cream" }, { "śmietanka", "cream" },
            { "йогурт", "yogurt" }, { "jogurt", "yogurt" },
            { "творог", "cottage cheese" }, { "кисломолочний сир", "cottage cheese" }, { "twaróg", "cottage cheese" },
            { "сметана", "sour cream" }, { "śmietana", "sour cream" },

            // Grains & Pantry
            { "рис", "rice" }, { "риса", "rice" }, { "ryż", "rice" },
            { "мука", "flour" }, { "муки", "flour" }, { "борошно", "flour" }, { "mąka", "flour" },
            { "макароны", "pasta" }, { "макарони", "pasta" }, { "паста", "pasta" }, { "makaron", "pasta" },
            { "спагетти", "spaghetti" }, { "спагеті", "spaghetti" },
            { "хлеб", "bread" }, { "хліб", "bread" }, { "chleb", "bread" },
            { "сахар", "sugar" }, { "цукор", "sugar" }, { "cukier", "sugar" },
            { "соль", "salt" }, { "сіль", "salt" }, { "sól", "salt" },
            { "гречка", "buckwheat" }, { "kasza gryczana", "buckwheat" },
            { "овсянка", "oats" }, { "вівсянка", "oats" }, { "płatki owsiane", "oats" },
            { "оливковое масло", "olive oil" }, { "оливкова олія", "olive oil" }, { "oliwa z oliwek", "olive oil" },

            // Fruits & Sweets
            { "яблоко", "apple" }, { "яблоки", "apple" }, { "яблуко", "apple" }, { "jabłko", "apple" },
            { "банан", "banana" }, { "бананы", "banana" }, { "банани", "banana" },
            { "лимон", "lemon" }, { "cytryna", "lemon" },
            { "лайм", "lime" }, { "limonka", "lime" },
            { "апельсин", "orange" }, { "pomarańcza", "orange" },
            { "клубника", "strawberry" }, { "полуниця", "strawberry" }, { "truskawki", "strawberry" },
            { "мёд", "honey" }, { "мед", "honey" }, { "miód", "honey" },
            { "шоколад", "chocolate" }, { "czekolada", "chocolate" },
        };

        private static readonly Dictionary<string, (string Ru, string Uk, string Pl)> CommonEnToLocal = new(StringComparer.OrdinalIgnoreCase)
        {
            ["tomato"] = ("Помидор", "Помідор", "Pomidor"),
            ["tomatoes"] = ("Помидоры", "Помідори", "Pomidory"),
            ["potato"] = ("Картофель", "Картопля", "Ziemniak"),
            ["potatoes"] = ("Картофель", "Картопля", "Ziemniaki"),
            ["onion"] = ("Лук", "Цибуля", "Cebula"),
            ["onions"] = ("Лук", "Цибуля", "Cebule"),
            ["garlic"] = ("Чеснок", "Часник", "Czosnek"),
            ["garlic clove"] = ("Зубчик чеснока", "Зубчик часнику", "Ząbek czosnku"),
            ["carrot"] = ("Морковь", "Морква", "Marchew"),
            ["carrots"] = ("Морковь", "Морква", "Marchewki"),
            ["cucumber"] = ("Огурец", "Огірок", "Ogórek"),
            ["pepper"] = ("Перец", "Перець", "Pieprz"),
            ["black pepper"] = ("Чёрный перец", "Чорний перець", "Czarny pieprz"),
            ["bell pepper"] = ("Болгарский перец", "Солодкий перець", "Papryka"),
            ["cabbage"] = ("Капуста", "Капуста", "Kapusta"),
            ["broccoli"] = ("Брокколи", "Броколі", "Brokuły"),
            ["spinach"] = ("Шпинат", "Шпинат", "Szpinak"),
            ["mushroom"] = ("Грибы", "Гриби", "Grzyby"),
            ["mushrooms"] = ("Грибы", "Гриби", "Grzyby"),
            ["chicken"] = ("Курица", "Курка", "Kurczak"),
            ["chicken breast"] = ("Куриная грудка", "Куряча грудка", "Pierś z kurczaka"),
            ["beef"] = ("Говядина", "Яловичина", "Wołowina"),
            ["pork"] = ("Свинина", "Свинина", "Wieprzowina"),
            ["lamb"] = ("Баранина", "Баранина", "Jagnięcina"),
            ["bacon"] = ("Бекон", "Бекон", "Boczek"),
            ["salmon"] = ("Лосось", "Лосось", "Łosoś"),
            ["shrimp"] = ("Креветки", "Креветки", "Krewetki"),
            ["prawns"] = ("Креветки", "Креветки", "Krewetki"),
            ["egg"] = ("Яйцо", "Яйце", "Jajko"),
            ["eggs"] = ("Яйца", "Яйця", "Jajka"),
            ["milk"] = ("Молоко", "Молоко", "Mleko"),
            ["cheese"] = ("Сыр", "Сир", "Ser"),
            ["parmesan"] = ("Пармезан", "Пармезан", "Parmezan"),
            ["butter"] = ("Сливочное масло", "Вершкове масло", "Masło"),
            ["cream"] = ("Сливки", "Вершки", "Śmietanka"),
            ["heavy cream"] = ("Жирные сливки", "Жирні вершки", "Śmietanka 30%"),
            ["sour cream"] = ("Сметана", "Сметана", "Śmietana"),
            ["rice"] = ("Рис", "Рис", "Ryż"),
            ["flour"] = ("Мука", "Борошно", "Mąka"),
            ["plain flour"] = ("Пшеничная мука", "Пшеничне борошно", "Mąka pszenna"),
            ["pasta"] = ("Паста", "Паста", "Makaron"),
            ["spaghetti"] = ("Спагетти", "Спагеті", "Spaghetti"),
            ["bread"] = ("Хлеб", "Хліб", "Chleb"),
            ["sugar"] = ("Сахар", "Цукор", "Cukier"),
            ["salt"] = ("Соль", "Сіль", "Sól"),
            ["water"] = ("Вода", "Вода", "Woda"),
            ["olive oil"] = ("Оливковое масло", "Оливкова олія", "Oliwa z oliwek"),
            ["vegetable oil"] = ("Растительное масло", "Рослинна олія", "Olej roślinny"),
            ["lemon"] = ("Лимон", "Лимон", "Cytryna"),
            ["honey"] = ("Мёд", "Мед", "Miód"),
            ["ginger"] = ("Имбирь", "Імбир", "Imbir"),
            ["parsley"] = ("Петрушка", "Петрушка", "Pietruszka"),
            ["basil"] = ("Базилик", "Базилік", "Bazylia"),
            ["soy sauce"] = ("Соевый соус", "Соєвий соус", "Sos sojowy"),
            ["tomato puree"] = ("Томатная паста", "Томатна паста", "Koncentrat pomidorowy"),
        };

        public static string ToEnglish(string input)
        {
            var trimmed = input.Trim().ToLowerInvariant();
            return ToEnglishMap.TryGetValue(trimmed, out var eng) ? eng : trimmed;
        }

        public static string? TryTranslateFromEnglish(string english, string targetLang)
        {
            if (string.IsNullOrWhiteSpace(english)) return english;
            if (targetLang.Equals("en", StringComparison.OrdinalIgnoreCase)) return english.Trim();

            var key = english.Trim();
            if (!CommonEnToLocal.TryGetValue(key, out var tuple) &&
                key.Length > 2 && key.EndsWith("s", StringComparison.OrdinalIgnoreCase))
            {
                CommonEnToLocal.TryGetValue(key[..^1], out tuple);
            }

            if (string.IsNullOrEmpty(tuple.Ru)) return null;

            return targetLang.ToLowerInvariant() switch
            {
                "ru" => tuple.Ru,
                "uk" => tuple.Uk,
                "pl" => tuple.Pl,
                _ => null
            };
        }

        public static string ToRussian(string english)
        {
            return TryTranslateFromEnglish(english, "ru") ?? english.Trim();
        }
    }
}
