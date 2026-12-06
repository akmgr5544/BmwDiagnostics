using System.CommandLine;
using System.Globalization;
using Diag.Cli.Shared;
using Diag.Services.Safety;
using Diag.Services.Snapshots;
using Diag.Services.Storage;
using Microsoft.Data.Sqlite;

namespace Diag.Cli.Features.Snapshots;

/// <summary>
/// <c>diag snapshots</c>: the fault lists saved before each clear. List them, delete them, or set how long they are
/// kept. Needs no car: it reads the data folder. Each list's id is <c>&lt;car file key&gt;-&lt;number&gt;</c>.
/// </summary>
internal sealed class SnapshotsCommand(CliConsole console, RetentionApplier retention, ConsolePrompt prompt, TimeProvider time)
{
    public Command Build()
    {
        var command = new Command("snapshots", "The fault lists saved before each clear: list, delete, or set automatic deletion.");
        command.Subcommands.Add(BuildList());
        command.Subcommands.Add(BuildDelete());
        command.Subcommands.Add(BuildRetention());
        return command;
    }

    private Command BuildList()
    {
        var store = new StoreOptions();
        var command = new Command("list", "List the saved fault lists.");
        store.AddTo(command);
        command.SetAction(async (parse, ct) =>
        {
            var dataDir = store.Read(parse);
            await retention.ApplyAsync(dataDir, ct);

            var stores = await OpenAllAsync(dataDir, ct);
            try
            {
                var rows = new List<(CarStore Store, FaultSnapshot Snapshot)>();
                foreach (var carStore in stores)
                {
                    rows.AddRange((await carStore.ListAsync(ct)).Select(s => (carStore, s)));
                }

                if (rows.Count == 0)
                {
                    await console.Out.WriteLineAsync("No saved fault lists.");
                    return Program.ExitOk;
                }

                foreach (var (carStore, snapshot) in rows.OrderBy(r => r.Snapshot.SavedAt).ThenBy(r => r.Snapshot.Id))
                {
                    var date = snapshot.SavedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                    var units = snapshot.Faults.Select(f => f.Unit).Distinct().Count();
                    await console.Out.WriteLineAsync(
                        $"{IdOf(carStore, snapshot)}  {date} UTC  {SavedListText.MaskVin(carStore.Vin)}  {units} units, {snapshot.Faults.Count} codes");
                }

                return Program.ExitOk;
            }
            finally
            {
                await DisposeAllAsync(stores);
            }
        });
        return command;
    }

    private Command BuildDelete()
    {
        var store = new StoreOptions();
        var id = new Argument<string?>("id") { Arity = ArgumentArity.ZeroOrOne, Description = "The id shown by 'snapshots list'." };
        var all = new Option<bool>("--all") { Description = "Delete every saved fault list of every car." };
        var command = new Command("delete", "Delete a saved fault list for good.") { id, all };
        store.AddTo(command);
        command.SetAction(async (parse, ct) =>
        {
            var idText = parse.GetValue(id);
            var deleteAll = parse.GetValue(all);
            if (deleteAll == (idText is not null))
            {
                await console.Error.WriteLineAsync("Give a list id, or --all.");
                return Program.ExitUsage;
            }

            var dataDir = store.Read(parse);
            await retention.ApplyAsync(dataDir, ct);

            var stores = await OpenAllAsync(dataDir, ct);
            try
            {
                return deleteAll ? await DeleteAllAsync(stores, ct) : await DeleteOneAsync(stores, idText!, ct);
            }
            finally
            {
                await DisposeAllAsync(stores);
            }
        });
        return command;
    }

    private Command BuildRetention()
    {
        var store = new StoreOptions();
        var days = new Argument<string>("days") { Description = $"How many days to keep saved fault lists (1 to {StoreSettings.MaxRetentionDays}), or 'off'." };
        var command = new Command("retention", "Set automatic deletion of old saved fault lists (off by default).") { days };
        store.AddTo(command);
        command.SetAction(async (parse, ct) =>
        {
            var text = parse.GetValue(days)!.Trim();
            var dataDir = store.Read(parse);
            if (text.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                StoreSettings.Off.Save(dataDir);
                await console.Out.WriteLineAsync("Automatic deletion is off.");
                return Program.ExitOk;
            }

            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                || count <= 0
                || count > StoreSettings.MaxRetentionDays)
            {
                await console.Error.WriteLineAsync($"Give a number of days from 1 to {StoreSettings.MaxRetentionDays}, or 'off'.");
                return Program.ExitUsage;
            }

            new StoreSettings(count).Save(dataDir);
            await console.Out.WriteLineAsync($"Saved fault lists older than {count} days will be deleted automatically.");
            return Program.ExitOk;
        });
        return command;
    }

    private async Task<int> DeleteAllAsync(List<CarStore> stores, CancellationToken ct)
    {
        var total = 0;
        foreach (var carStore in stores)
        {
            total += (await carStore.ListAsync(ct)).Count;
        }

        if (total == 0)
        {
            await console.Out.WriteLineAsync("No saved fault lists.");
            return Program.ExitOk;
        }

        var question = total == 1 ? "Delete the saved fault list permanently?" : $"Delete all {total} saved fault lists permanently?";
        if (!await prompt.ConfirmFactAsync(new OwnerFact("delete", question), ct))
        {
            await console.Out.WriteLineAsync("Nothing was deleted.");
            return Program.ExitRefused;
        }

        var deleted = 0;
        foreach (var carStore in stores)
        {
            deleted += await carStore.DeleteAllAsync(ct);
        }

        await console.Out.WriteLineAsync($"Deleted {SavedListText.Count(deleted)}.");
        return Program.ExitOk;
    }

    private async Task<int> DeleteOneAsync(List<CarStore> stores, string id, CancellationToken ct)
    {
        var (carStore, number) = await FindAsync(stores, id, ct);
        if (carStore is null)
        {
            await console.Error.WriteLineAsync($"There is no saved fault list with the id {id}.");
            return Program.ExitNotFound;
        }

        if (!await prompt.ConfirmFactAsync(new OwnerFact("delete", $"Delete saved fault list {id} permanently?"), ct))
        {
            await console.Out.WriteLineAsync("Nothing was deleted.");
            return Program.ExitRefused;
        }

        await carStore.DeleteAsync(number, ct);
        await console.Out.WriteLineAsync($"Deleted saved fault list {id}.");
        return Program.ExitOk;
    }

    /// <summary>The car file and list number for an id like <c>1a2b3c4d-7</c>, or null when no saved list has that id.</summary>
    private static async Task<(CarStore? Store, long Number)> FindAsync(List<CarStore> stores, string id, CancellationToken ct)
    {
        var dash = id.LastIndexOf('-');
        if (dash <= 0 || !long.TryParse(id[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return (null, 0);
        }

        var key = id[..dash];
        foreach (var carStore in stores.Where(s => s.FileKey.Equals(key, StringComparison.OrdinalIgnoreCase)))
        {
            if ((await carStore.ListAsync(ct)).Any(s => s.Id == number))
            {
                return (carStore, number);
            }
        }

        return (null, 0);
    }

    private static string IdOf(CarStore carStore, FaultSnapshot snapshot) => $"{carStore.FileKey}-{snapshot.Id}";

    /// <summary>Opens every car file in the data folder. A file that isn't a readable car file is skipped.</summary>
    private async Task<List<CarStore>> OpenAllAsync(string dataDir, CancellationToken ct)
    {
        var stores = new List<CarStore>();
        var folder = Path.Combine(dataDir, "cars");
        if (!Directory.Exists(folder))
        {
            return stores;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.sqlite").Order())
        {
            try
            {
                stores.Add(await CarStore.OpenExistingAsync(file, time, ct));
            }
            catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
            {
                // Not a readable car file: leave it alone.
            }
        }

        return stores;
    }

    private static async Task DisposeAllAsync(List<CarStore> stores)
    {
        foreach (var carStore in stores)
        {
            await carStore.DisposeAsync();
        }
    }
}
