using System.Text.Json.Nodes;
using Anode.Core.Util;

namespace Anode.Mcp;

internal static partial class Tools
{
    internal const string Refusal = "Anode needs Windows 10 or 11 Pro, Enterprise or Education, or Windows Server. "
        + "This host only lists Anode's tools; none of them can run here. Install Anode on a Windows PC: " + Links.Install;

    internal static string ValidateArguments(string name, JsonObject arguments) => Refusal;
}
