using System.CommandLine;
using Diag.Cli.Shared;
using Diag.Knowledge.Exceptions;
using Diag.Knowledge.Loading;

namespace Diag.Cli.Features.PackCheck;

/// <summary><c>diag pack-check &lt;dir&gt;</c>: validates a knowledge pack and lists every problem.</summary>
internal sealed class PackCheckCommand(CliConsole console, IKnowledgePackSource packs)
{
    public Command Build()
    {
        var directory = new Argument<string>("directory") { Description = "The knowledge pack directory to check." };

        var command = new Command("pack-check", "Check a knowledge pack for mistakes.") { directory };
        command.SetAction(async (parse, _) =>
        {
            try
            {
                var pack = packs.Load(parse.GetValue(directory)!);
                await console.Out.WriteLineAsync(
                    $"Pack {pack.Id} {pack.Version}: {pack.Modules.Count} modules, {pack.FaultCount} fault entries. OK.");
                return Program.ExitOk;
            }
            catch (KnowledgePackException ex)
            {
                foreach (var problem in ex.Problems)
                {
                    await console.Error.WriteLineAsync(problem);
                }

                return Program.ExitPackError;
            }
        });
        return command;
    }
}
