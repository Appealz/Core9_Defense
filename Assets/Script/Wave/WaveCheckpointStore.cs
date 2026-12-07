using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

public interface IWaveCheckpointStore
{
    WaveCheckpointEntry Load(int wave);
    bool Save(int wave, WaveCheckpointEntry entry);
}

public sealed class WaveCheckpointEntry
{
    public double? BaselineCp;
    public WaveCheckpointSnapshot Snapshot;
}

public sealed class WaveCheckpointFileStore : IWaveCheckpointStore
{
    private readonly string _directory;

    public WaveCheckpointFileStore(string directory) => _directory = directory;

    public static WaveCheckpointFileStore ForAccount() =>
        new(Path.Combine(Application.persistentDataPath, "WaveCheckpoints"));

    private string GetPath(int wave) => Path.Combine(_directory, wave.ToString(CultureInfo.InvariantCulture) + ".json");

    public WaveCheckpointEntry Load(int wave)
    {
        try
        {
            string path = GetPath(wave);
            if (!File.Exists(path))
                return null;

            string text = File.ReadAllText(path);
            int separator = text.IndexOf('\n');
            if (separator != 64)
                return null;

            string json = text.Substring(separator + 1);
            if (!string.Equals(text.Substring(0, separator), Hash(json), StringComparison.Ordinal))
                return null;

            WaveCheckpointEntry entry = JsonConvert.DeserializeObject<WaveCheckpointEntry>(json);
            if (entry?.Snapshot != null &&
                (entry.Snapshot.Version != WaveCheckpointSnapshot.CurrentVersion || entry.Snapshot.Wave != wave))
                return null;

            return entry;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public bool Save(int wave, WaveCheckpointEntry entry)
    {
        string path = GetPath(wave);
        string temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(_directory);
            string json = JsonConvert.SerializeObject(entry, Formatting.None);
            byte[] bytes = Encoding.UTF8.GetBytes(Hash(json) + "\n" + json);
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }

            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Debug.LogWarning($"Cannot save Wave {wave} checkpoint: {exception.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string Hash(string json)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "");
    }
}
