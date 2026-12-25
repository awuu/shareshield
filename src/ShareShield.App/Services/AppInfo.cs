namespace ShareShield.App.Services;

public static class AppInfo
{
    public const string Name = "ShareShield";
    public const string Author = "Adrian Wolszczak";

    /// <summary>The author's GitHub page. The link is hidden while this is empty.</summary>
    public const string GitHubUrl = "https://github.com/awuu";

    public static string Version => typeof(AppInfo).Assembly.GetName().Version!.ToString(3);
    public static string ExePath => Environment.ProcessPath!;

    /// <summary>Tests can limit the window list to one program, to stay away from real windows.</summary>
    public static string? OnlyProgram => Environment.GetEnvironmentVariable("SHARESHIELD_ONLY");
}
