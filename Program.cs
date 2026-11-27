using System.Text.Encodings.Web;
using System.Text.Unicode;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All));

var connectionString = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? "Host=localhost;Port=5432;Database=app;Username=postgres;Password=1234";
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));

var app = builder.Build();

var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
await using (var create = dataSource.CreateCommand(
    "CREATE TABLE IF NOT EXISTS players (id SERIAL PRIMARY KEY, name TEXT NOT NULL, goals INTEGER NOT NULL DEFAULT 0)"))
{
    await create.ExecuteNonQueryAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/players", async (NpgsqlDataSource db) =>
{
    var list = new List<PlayerItem>();
    await using var cmd = db.CreateCommand("SELECT id, name, goals FROM players ORDER BY id");
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        list.Add(new PlayerItem(reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2)));
    }
    return Results.Ok(list);
});

app.MapGet("/players/{id:int}", async (int id, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand("SELECT id, name, goals FROM players WHERE id = $1");
    cmd.Parameters.AddWithValue(id);
    await using var reader = await cmd.ExecuteReaderAsync();
    if (!await reader.ReadAsync())
    {
        return Results.NotFound();
    }
    return Results.Ok(new PlayerItem(reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2)));
});

app.MapPost("/players", async (PlayerInput input, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand("INSERT INTO players (name, goals) VALUES ($1, $2) RETURNING id");
    cmd.Parameters.AddWithValue(input.Name);
    cmd.Parameters.AddWithValue(input.Goals);
    var id = (int)(await cmd.ExecuteScalarAsync());
    return Results.Created($"/players/{id}", new PlayerItem(id, input.Name, input.Goals));
});

app.MapPut("/players/{id:int}", async (int id, PlayerInput input, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand("UPDATE players SET name = $1, goals = $2 WHERE id = $3");
    cmd.Parameters.AddWithValue(input.Name);
    cmd.Parameters.AddWithValue(input.Goals);
    cmd.Parameters.AddWithValue(id);
    var rows = await cmd.ExecuteNonQueryAsync();
    return rows == 0 ? Results.NotFound() : Results.Ok(new PlayerItem(id, input.Name, input.Goals));
});

app.MapDelete("/players/{id:int}", async (int id, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand("DELETE FROM players WHERE id = $1");
    cmd.Parameters.AddWithValue(id);
    var rows = await cmd.ExecuteNonQueryAsync();
    return rows == 0 ? Results.NotFound() : Results.NoContent();
});

app.Run();

record PlayerItem(int Id, string Name, int Goals);
record PlayerInput(string Name, int Goals);
