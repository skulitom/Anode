using System.Text;
using Anode.Mcp;

namespace Anode;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is ["mcp"])
        {
            var utf8 = new UTF8Encoding(false);
            using var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
            using var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true };
            var session = new McpSession((_, _, _) => Task.FromResult(McpSession.TextResult(Tools.Refusal, isError: true)));
            await session.RunAsync(stdin, stdout);
            return 0;
        }
        if (args is ["version" or "--version"])
        {
            Console.WriteLine($"anode {typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "unknown"}");
            return 0;
        }
        Console.Error.WriteLine("Anode needs Windows 10 or 11. Only 'anode mcp' starts on this host.");
        return 1;
    }
}
