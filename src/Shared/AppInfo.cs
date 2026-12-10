// Names, versions and addresses shared by the helper app and the feed builder.
namespace GoldsmithHelper
{
    public static class AppInfo
    {
        public const string Name = "Goldsmith Helper";

        // The helper's version. Also used for the assembly version (Program.cs) and must match
        // updates/latest.txt when a release is published.
        public const string Version = "1.0.12";

        // The Goldsmith addon version this helper bundles.
        public const string AddonVersion = "0.9.7";

        // The GitHub repository that publishes the market feed and helper updates.
        // A fork that publishes its own feed and builds changes this.
        public const string Repository = "b99h/goldsmith-market";

        // The market feed is a GitHub release that the feed workflow refreshes.
        public const string FeedBase = "https://github.com/" + Repository + "/releases/download/feed/";

        // Helper updates: updates/latest.txt and the setup it names.
        public const string UpdateBase = "https://raw.githubusercontent.com/" + Repository + "/main/updates/";
    }
}
