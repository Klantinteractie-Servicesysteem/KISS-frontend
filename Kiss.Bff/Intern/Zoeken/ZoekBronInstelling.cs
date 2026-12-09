namespace Kiss.Bff.Intern.Zoeken
{
    /// <summary>
    /// Weight of one search source (Elasticsearch index). Only sources that deviate from
    /// <see cref="Extern.Elasticsearch.SearchSourceWeight.Default"/> are stored.
    /// </summary>
    public class ZoekBronInstelling
    {
        public string Index { get; set; } = null!;
        public double Weight { get; set; }
        public DateTimeOffset? DateUpdated { get; set; }
    }
}
