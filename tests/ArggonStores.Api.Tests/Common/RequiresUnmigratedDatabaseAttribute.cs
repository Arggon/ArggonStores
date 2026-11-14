namespace ArggonStores.Tests.Common;

/// <summary>
/// Opt a test class out of the migrated template database used by
/// <see cref="PostgreSqlDatabaseFixture{TTestClass}"/>. Migration test classes migrate their
/// own database to a specific target (or start from an empty one), so they need
/// <see cref="PostgreSqlDatabaseFixture{TTestClass}"/> to keep applying the EF migrations
/// per class instead of cloning the fully migrated template.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresUnmigratedDatabaseAttribute : Attribute
{
}
