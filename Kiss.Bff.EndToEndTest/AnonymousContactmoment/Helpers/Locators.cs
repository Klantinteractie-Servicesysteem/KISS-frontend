using Microsoft.Playwright;
using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;

namespace Kiss.Bff.EndToEndTest.AnonymousContactmomentBronnen.Helpers
{
    public static class Locators
    {
        // During development, it is essential to include the ARIA role to ensure the element is located accurately, rather than relying on the class name.
        /// <summary>
        /// Limits the search to the kennisbank source, so that results from other sources
        /// cannot push a kennisartikel off the first page.
        /// </summary>
        public static Task FilterSearchOnKennisbankAsync(this IPage page)
        {
            return page.GetByRole(AriaRole.Checkbox, new() { Name = "kennisbank", Exact = true }).CheckAsync();
        }

        public static ILocator GetGlobalSearch(this IPage page)
        {
            return page.Locator(".contactmomentLoopt").GetByRole(AriaRole.Combobox);
        }

        public static ILocator GetGlobalSearchResults(this IPage page)
        {
            return page.Locator(".search-results.isExpanded").GetByRole(AriaRole.Navigation).First.GetByRole(AriaRole.Link);
        }

        public static ILocator GetSmoelenboekCheckbox(this IPage page)
        {
            return page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new System.Text.RegularExpressions.Regex("^smoelenboek$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) });
        }

        public static ILocator GetVACCheckbox(this IPage page)
        {
            return page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new System.Text.RegularExpressions.Regex("^vac$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) });
        }

        public static ILocator GetKennisbankCheckbox(this IPage page)
        {
            return page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new System.Text.RegularExpressions.Regex("^kennisbank$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) });
        }

        public static ILocator GetInfoNlCheckbox(this IPage page)
        {
            return page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new System.Text.RegularExpressions.Regex("^info\\.nl$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) });
        }
        public static ILocator GetBijzonderhedenTab(this IPage page)
        {
            return page.GetByRole(AriaRole.Link, new() { Name = "Bijzonderheden" });
        }
               

        public static ILocator GetPersonenAfrondenButton(this IPage page)
        {
            return page.GetByRole(AriaRole.Button, new() { Name = "Afronden" });
        }

        public static ILocator GetAfhandelingForm(this IPage page)
        {
            return page.Locator("form.afhandeling");
        }

        public static ILocator GetVraagField(this IPage page)
        {
            return page.GetByLabel("Vraag", new() { Exact = true });
        }
        public static ILocator GetAfdelingField(this IPage page)
        {
            return page.Locator("input[type=\"search\"]");
        } 
       
    }
   }
