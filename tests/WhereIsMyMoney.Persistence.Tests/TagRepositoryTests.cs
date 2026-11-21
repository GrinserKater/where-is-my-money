using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

public class TagRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly TagRepository    _repository;

    public TagRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context    = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new TagRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static TagEntity Build(string name = "holiday", bool isArchived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        IsArchived = isArchived,
    };

    [Fact]
    public async Task AddAsync_And_FetchAllAsync_RoundTripNameAndArchivedFlag()
    {
        await _repository.AddAsync(Build("holiday"));
        await _repository.AddAsync(Build("work", isArchived: true));
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.Single(t => t.Name == "holiday").IsArchived);
        Assert.True(result.Value!.Single(t => t.Name == "work").IsArchived);
    }

    [Fact]
    public async Task UpdateAsync_PersistsRenameAndArchiving()
    {
        var tag = Build("holiday");
        await _repository.AddAsync(tag);

        tag.Name       = "trip";
        tag.IsArchived = true;
        var result     = await _repository.UpdateAsync(tag);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var stored = await _context.Set<TagEntity>().SingleAsync();
        Assert.Equal("trip", stored.Name);
        Assert.True(stored.IsArchived);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheTag()
    {
        var tag = Build();
        await _repository.AddAsync(tag);

        var result = await _repository.DeleteAsync(tag);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<TagEntity>().CountAsync());
    }
}
