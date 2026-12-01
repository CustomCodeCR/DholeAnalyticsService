using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class MigrationSnapshotTests
{
    [TestMethod]
    public void MigrationSnapshotMatchesRuntimeModel()
    {
        var options = new DbContextOptionsBuilder<ServiceDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused;Password=unused").Options;
        using var db = new ServiceDbContext(options);
        var model = db.GetService<IDesignTimeModel>().Model;
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!;
        var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot.Model, designTime: true);
        var changes = db.GetService<IMigrationsModelDiffer>().GetDifferences(
            initialized.GetRelationalModel(), model.GetRelationalModel());
        if (changes.Count > 0)
        {
            var sql = db.GetService<IMigrationsSqlGenerator>().Generate(changes, model);
            Assert.Fail("Migration drift: " + string.Join("\n", sql.Select(x => x.CommandText)));
        }
    }
}
