using System.Reflection;

namespace TheLostRobotStory.Core
{
    // The version set in the .csproj, e.g. "0.9.0-beta". Shown on the main menu and written
    // into crash.log so bug reports say which build they came from.
    public static class GameVersion
    {
        public static readonly string Text =
            typeof(GameVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "dev";
    }
}
