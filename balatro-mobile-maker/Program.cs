using System.Linq;

namespace balatro_mobile_maker;

/// <summary>
/// Entry point for the save transfer tool.
/// </summary>
internal static class Program
{
    public static bool _verboseMode;

    public static void Main(string[] args)
    {
        _verboseMode = args.Contains("--verbose");

        View mainView = new View();
        mainView.Begin();
    }
}
