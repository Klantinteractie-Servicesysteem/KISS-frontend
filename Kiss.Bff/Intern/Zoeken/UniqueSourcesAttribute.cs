using System.ComponentModel.DataAnnotations;

namespace Kiss.Bff.Intern.Zoeken
{
    public sealed class UniqueSourcesAttribute() : ValidationAttribute("Een bron mag maar één keer voorkomen.")
    {
        public override bool IsValid(object? value) =>
            value is not ZoekBronWeightModel[] items
            || (items.All(x => x is not null) && items.DistinctBy(x => x.Index).Count() == items.Length);
    }
}
