using System;
using System.IO;
using System.Xml.Linq;

namespace Waila;

internal enum SettingsError
{
    None,
    LoadFailed,
    SaveFailed
}

internal sealed class SettingsStore
{
    private static readonly XElement schema = HudSettings.Defaults.ToXml();
    private readonly string path;
    private bool unreadable;
    private SettingsError error;
    public HudSettings Current { get; private set; }
    public bool Dirty { get; private set; }
    public string? Error => error == SettingsError.None ? null : Text.Enum(error);

    public SettingsStore(string path, HudSettings defaults)
    {
        this.path = path;
        Current = defaults;
        try
        {
            using FileStream stream = File.OpenRead(path);
            Current = Read(stream, defaults);
        }
        catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
        {
            // Missing preferences are the normal first-run state.
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
            exception is FormatException || exception is System.Xml.XmlException)
        {
            unreadable = true;
            error = SettingsError.LoadFailed;
            ModApi.ReportFailure(Error!, exception);
        }
    }

    internal static HudSettings Read(Stream stream, HudSettings defaults)
    {
        XElement root = XmlConfig.Load(stream);
        if (root.Name != "wailaSettings" || root.HasElements || XmlConfig.RequiredAttribute(root, "version") != "1")
            throw new FormatException("Unsupported Waila settings format.");
        XmlConfig.ValidateAttributes(root, schema);
        return HudSettings.Read(root, XmlConfig.ReadEnum<HudAnchor>(root, "anchor"), XmlConfig.ReadInt(root, "x"), XmlConfig.ReadInt(root, "y"), defaults: defaults);
    }

    public void Update(HudSettings settings)
    {
        if (ReferenceEquals(Current, settings) && !unreadable)
            return;
        Current = settings;
        Dirty = true;
    }

    /// <summary>Writes a complete sibling file before atomically replacing the saved preferences.</summary>
    public bool Save()
    {
        if (!Dirty)
            return true;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool temporaryCreated = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? throw new InvalidOperationException("Settings path has no parent directory."));
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                new XDocument(Current.ToXml()).Save(stream);
                stream.Flush(flushToDisk: true);
            }
            if (unreadable && File.Exists(path))
            {
                // Never destroy an invalid configuration the user might want to repair.
                string backup = path + ".invalid";
                if (File.Exists(backup))
                    backup += "." + Guid.NewGuid().ToString("N");
                File.Copy(path, backup);
            }
            if (File.Exists(path))
                File.Replace(temporary, path, destinationBackupFileName: null);
            else
                File.Move(temporary, path);
            Dirty = false;
            unreadable = false;
            error = SettingsError.None;
            return true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            error = SettingsError.SaveFailed;
            ModApi.ReportFailure(Error!, exception);
            return false;
        }
        finally
        {
            if (temporaryCreated && File.Exists(temporary))
            {
                try { File.Delete(temporary); }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    ModApi.ReportFailure("Could not remove Waila's temporary settings file: " + temporary, exception);
                }
            }
        }
    }
}
