namespace Dhole.Analytics.Domain.Catalog;

public enum PublicationState { Draft, Published, Retired }
public enum FieldDataType { Text, Identifier, Integer, Decimal, Boolean, Date, DateTimeUtc }
public enum FieldRole { Identifier, Dimension, Measure }
public enum Sensitivity { Internal, Restricted, Personal, Financial }
public enum RelationshipCardinality { OneToOne, ManyToOne, OneToMany, ManyToMany }
public enum DataAvailability { Unavailable, Partial, Available }

/// <summary>Metadata only. The origin service remains the owner of data and access policy.</summary>
public sealed record DataSourceDefinition(
    string Key, string OwnerService, string ContractReference, string ContractVersion,
    IReadOnlyList<string> RequiredScopes, string RowAccessPolicyKey,
    DataAvailability Availability);

public sealed record DatasetFieldDefinition(
    string Key, string NameEs, string NameEn, string Description,
    FieldDataType DataType, FieldRole Role, bool Nullable, Sensitivity Sensitivity,
    string? Unit, string? Currency, string? TimeZone, string? Format,
    IReadOnlyList<string> RequiredScopes);

public sealed record DatasetDefinition(
    string SourceKey, string Key, int SchemaVersion, string NameEs, string NameEn,
    string Description, string Grain, PublicationState State,
    IReadOnlyList<string> RequiredScopes, IReadOnlyList<DatasetFieldDefinition> Fields,
    DateTimeOffset? LastSuccessfulProjectionUtc, DateTimeOffset? CoverageFromUtc,
    DateTimeOffset? CoverageToUtc, DataAvailability Availability);

public sealed record DatasetRelationshipDefinition(
    string Key, string FromDataset, int FromSchemaVersion, string FromField,
    string ToDataset, int ToSchemaVersion, string ToField,
    RelationshipCardinality Cardinality, bool Approved);

public sealed record MetricDefinition(
    string Key, int Version, string DatasetKey, int DatasetSchemaVersion,
    string NameEs, string NameEn, string OwnerService, string Definition,
    string Formula, IReadOnlyList<string> FieldDependencies,
    IReadOnlyList<string> RequiredScopes, string InclusionRule, string ExclusionRule,
    DateTimeOffset EffectiveFromUtc, PublicationState State, bool Official);
