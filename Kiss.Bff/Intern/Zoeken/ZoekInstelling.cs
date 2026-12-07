namespace Kiss.Bff.Intern.Zoeken
{
    /// <summary>
    /// Single-row table (Id is always <see cref="SingletonId"/>) holding the search settings.
    /// When the row does not exist, <see cref="Extern.Elasticsearch.SearchPrecision.Default"/> applies.
    /// </summary>
    public class ZoekInstelling
    {
        public const int SingletonId = 1;

        public int Id { get; set; } = SingletonId;
        public int Precision { get; set; }
        public DateTimeOffset? DateUpdated { get; set; }
    }
}
