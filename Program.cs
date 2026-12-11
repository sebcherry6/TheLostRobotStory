using System;
using System.IO;

// Any crash gets written to crash.log (next to the exe and in the save folder)
// so I can see what went wrong instead of just an exit code.
AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteCrashLog(e.ExceptionObject as Exception);

try
{
    using var game = new TheLostRobotStory.Game1();
    game.Run();
}
catch (Exception ex)
{
    WriteCrashLog(ex);
    throw;
}

static void WriteCrashLog(Exception ex)
{
    if (ex == null)
        return;

    string report = $"[{DateTime.Now}] v{TheLostRobotStory.Core.GameVersion.Text} {Environment.OSVersion}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}";

    try { File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "crash.log"), report); } catch { }

    try
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TheLostRobotStory");
        Directory.CreateDirectory(folder);
        File.AppendAllText(Path.Combine(folder, "crash.log"), report);
    }
    catch { }
}