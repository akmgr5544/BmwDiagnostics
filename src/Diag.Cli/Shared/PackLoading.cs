using Diag.Knowledge.Exceptions;
using Diag.Knowledge.Loading;
using Diag.Knowledge.Model;

namespace Diag.Cli.Shared;

/// <summary>
/// Loads the knowledge pack for a command, before it connects to a car, so a bad or demo pack never touches a real car.
/// </summary>
internal sealed class PackLoading(CliConsole console, IKnowledgePackSource packs)
{
    public const string DemoPackRefusedMessage = "The demo pack contains made-up data and can't be used with a real car.";

    /// <summary>The pack, or null with the exit code to return after the problem has been printed.</summary>
    public async Task<(KnowledgePack? Pack, int ExitCode)> TryLoadAsync(string? directory, bool simulated)
    {
        KnowledgePack pack;
        try
        {
            pack = packs.Load(directory ?? packs.DefaultDirectory(simulated));
        }
        catch (KnowledgePackException ex)
        {
            foreach (var problem in ex.Problems)
            {
                await console.Error.WriteLineAsync(problem);
            }

            return (null, Program.ExitPackError);
        }

        if (pack.IsDemo && !simulated)
        {
            await console.Error.WriteLineAsync(DemoPackRefusedMessage);
            return (null, Program.ExitPackError);
        }

        return (pack, Program.ExitOk);
    }
}
