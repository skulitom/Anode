namespace Anode.Core.Display;

// The seat and both MCP hosts use these limits for the same display modes.
internal readonly partial record struct DisplayMode
{
    public const int MinWidth = 640, MinHeight = 480, MaxSide = 8192;

    /// <summary>The steps Windows offers under Settings > System > Display > Scale.</summary>
    public static readonly int[] Scales = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
}
