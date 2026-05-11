namespace Thunderbolt.Persistence.Configuration;

public sealed class MartenOptions
{
    public const string SectionName = "Marten";

    public string ConnectionString { get; set; } = string.Empty;
    public string SchemaName { get; set; } = "thunderbolt";
    public bool UseConjoindTenancy { get; set; } = true;
    public bool AutoCreateSchemaObjects { get; set; } = true;
}
