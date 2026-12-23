using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kiss.Bff.Extern.ZaakGerichtWerken.Zaaksysteem
{
    /// <summary>
    /// Gepagineerd antwoord van het zaaksysteem. Alleen de velden die we gebruiken.
    /// </summary>
    public class ZakenPaginatedResponse
    {
        [JsonPropertyName("count")]
        public int Count { get; set; }

        [JsonPropertyName("results")]
        public List<ZaakResource> Results { get; set; } = new();
    }

    public class ZakenListResponse
    {
        [JsonPropertyName("count")]
        public required int Count { get; init; }

        [JsonPropertyName("results")]
        public required List<ZaakResource> Results { get; init; }
    }

    /// <summary>
    /// Een zaak uit het zaaksysteem. Alleen de velden die we nodig hebben zijn gemodelleerd;
    /// de rest wordt transparant doorgegeven via JsonExtensionData.
    /// </summary>
    public class ZaakResource
    {
        [JsonPropertyName("zaaktype")]
        public required string Zaaktype { get; set; }

        [JsonPropertyName("_zaaktype")]
        public ZaaktypeResource? ZaaktypeDetails { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
    }

    /// <summary>
    /// Zaaktype uit de catalogi API. Alleen de velden die we nodig hebben;
    /// de rest gaat transparant mee naar de frontend.
    /// </summary>
    public class ZaaktypeResource
    {
        [JsonPropertyName("omschrijving")]
        public string? Omschrijving { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
    }

    /// <summary>Link between a case and an informatieobject (document).</summary>
    internal class ZaakInformatieObjectResource
    {
        [JsonPropertyName("zaak")]
        public string? Zaak { get; set; }

        [JsonPropertyName("informatieobject")]
        public string? InformatieObject { get; set; }
    }
}
