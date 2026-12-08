using System;
using System.IO;
using System.Text;

internal sealed class InstallProfile
{
    internal const string FileName = "NullGlyph.install";
    internal const int Icons = 1, SharedEmoji = 2, Discord = 4, All = 7;
    internal static readonly string DefaultExports = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NullGlyph Exports");
    internal static readonly string UserDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NullGlyph");
    internal static readonly string LocationFile = Path.Combine(UserDirectory, "install-location.txt");

    internal int Packs = All;
    internal string Exports = DefaultExports;

    internal static InstallProfile Read(string directory)
    {
        var profile = new InstallProfile();
        try
        {
            var lines = File.ReadAllLines(Path.Combine(directory, FileName), Encoding.UTF8);
            int packs;
            if (lines.Length == 2 && int.TryParse(lines[0], out packs) && packs > 0 && packs <= All)
            {
                profile.Packs = packs;
                profile.Exports = lines[1];
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return profile;
    }

    internal static bool HasPack(string name, int packs)
    {
        switch (name)
        {
            case "lucide.json.gz":
            case "tabler.json.gz":
            case "ph.json.gz":
            case "simple-icons.json.gz":
            case "streamline.json.gz":
                return (packs & Icons) != 0;
            case "openmoji.json.gz":
                return (packs & SharedEmoji) != 0;
            case "unicode-emoji.json.gz":
                return (packs & (SharedEmoji | Discord)) != 0;
            case "twemoji.json.gz":
            case "fluent-emoji-flat.json.gz":
            case "noto-animated.json":
            case "noto-animated.zip":
            case "blob-community.json":
            case "blob-community.zip":
                return (packs & Discord) != 0;
            default:
                return false;
        }
    }
}
