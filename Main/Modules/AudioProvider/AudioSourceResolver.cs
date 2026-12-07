// ==============================================================================
// 文件: AudioSourceResolver.cs
// 命名空间: BlueRandom.Modules.AudioProvider
// 作用: 音频资源解析器。将「自定义资源 ID」或「内置资源键名」转换为可解码的本地文件，
//       并按真实内容魔数选择解码器，同时提供内容寻址的临时文件缓存。
// ==============================================================================

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NAudio.Vorbis;
using NAudio.Wave;

namespace BlueRandom.Modules.AudioProvider;

/// <summary>
/// 音频资源解析与解码器工厂。
/// </summary>
internal static class AudioSourceResolver
{
    private static readonly object _dirLock = new();
    private static string? _cacheDir;

    /// <summary>
    /// 解析请求中的音频资源，落地为可解码的本地文件路径。
    /// </summary>
    /// <param name="resourceId">自定义资源 ID（customs 仓储中的条目）。</param>
    /// <param name="builtinKey">内置资源键名（ResourceCache 内存缓存）。</param>
    /// <returns>本地音频文件绝对路径；无可用资源时返回 null。</returns>
    public static string? ResolveToFile(string? resourceId, string? builtinKey)
    {
        if (!string.IsNullOrEmpty(resourceId))
        {
            var custom = CustomsStore.LoadCustom(resourceId);
            if (custom != null && !string.IsNullOrEmpty(custom.Base64))
            {
                try
                {
                    byte[] bytes = Convert.FromBase64String(CustomsStore.CleanBase64(custom.Base64));
                    string ext = DetectExtension(bytes) ?? NormalizeExtension(Path.GetExtension(custom.FileName)) ?? ".mp3";
                    return Materialize(custom.Id, bytes, ext);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Audio", $"自定义音频解码失败 [{resourceId}]: {ex.Message}");
                }
            }
        }

        if (!string.IsNullOrEmpty(builtinKey))
        {
            byte[]? bytes = ResourceCache.GetAudioBytes(builtinKey);
            if (bytes != null && bytes.Length > 0)
            {
                string ext = DetectExtension(bytes)
                             ?? NormalizeExtension(Path.GetExtension(builtinKey))
                             ?? ".wav";
                return Materialize(Path.GetFileNameWithoutExtension(builtinKey), bytes, ext);
            }
        }

        return null;
    }

    /// <summary>
    /// 按扩展名创建对应解码器：ogg/oga 走纯托管 Vorbis，其余交由 NAudio 的通用文件读取器。
    /// </summary>
    /// <param name="path">本地音频文件路径。</param>
    /// <returns>可读取的音频流。</returns>
    public static WaveStream CreateReader(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".ogg" or ".oga"
            ? new VorbisWaveReader(path)
            : new AudioFileReader(path);
    }

    /// <summary>
    /// 通过文件头魔数判定真实音频容器格式，避免扩展名与实际内容不符导致解码器选错。
    /// </summary>
    /// <param name="bytes">音频字节流。</param>
    /// <returns>规范化扩展名（含点）；无法识别返回 null。</returns>
    public static string? DetectExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 4)
        {
            // OggS
            if (bytes[0] == 0x4F && bytes[1] == 0x67 && bytes[2] == 0x67 && bytes[3] == 0x53) return ".ogg";
            // RIFF....WAVE
            if (bytes.Length >= 12 &&
                bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                bytes[8] == 0x57 && bytes[9] == 0x41 && bytes[10] == 0x56 && bytes[11] == 0x45) return ".wav";
            // fLaC
            if (bytes[0] == 0x66 && bytes[1] == 0x4C && bytes[2] == 0x61 && bytes[3] == 0x43) return ".flac";
            // FORM....AIFF
            if (bytes.Length >= 12 &&
                bytes[0] == 0x46 && bytes[1] == 0x4F && bytes[2] == 0x52 && bytes[3] == 0x4D) return ".aiff";

            // ID3 标签头 → 多为 MP3
            if (bytes[0] == 0x49 && bytes[1] == 0x44 && bytes[2] == 0x33) return ".mp3";

            // MPEG 音频帧同步字 0xFFE0（层与版本位非零）
            if (bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0) return ".mp3";

            // MP4 容器：....ftyp
            if (bytes.Length >= 12 && bytes[4] == 0x66 && bytes[5] == 0x74 && bytes[6] == 0x79 && bytes[7] == 0x70)
                return ".m4a";
        }
        return null;
    }

    /// <summary>
    /// 将音频字节写入内容寻址的临时文件，已存在则直接复用。
    /// 文件名携带内容哈希，换歌后绝不会误用旧文件。
    /// </summary>
    /// <param name="id">资源标识（自定义 ID 或内置键名）。</param>
    /// <param name="bytes">音频字节流。</param>
    /// <param name="ext">规范化扩展名。</param>
    /// <returns>临时文件绝对路径。</returns>
    public static string Materialize(string id, byte[] bytes, string ext)
    {
        string dir = GetCacheDir();
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).Substring(0, 8).ToLowerInvariant();
        string safeId = SanitizeFileName(string.IsNullOrWhiteSpace(id) ? "audio" : id);
        string path = Path.Combine(dir, $"{safeId}_{hash}{ext}");

        if (File.Exists(path) && new FileInfo(path).Length == bytes.Length) return path;

        string temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
        return path;
    }

    /// <summary>
    /// 清理临时音频缓存目录中的历史文件（供启动阶段调用）。
    /// </summary>
    public static void PurgeCache()
    {
        try
        {
            string dir = GetCacheDir();
            foreach (var file in Directory.GetFiles(dir))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("Audio", $"清理音频缓存失败: {ex.Message}");
        }
    }

    private static string GetCacheDir()
    {
        lock (_dirLock)
        {
            if (_cacheDir != null) return _cacheDir;
            _cacheDir = Path.Combine(Path.GetTempPath(), "BlueRandom_Audio");
            Directory.CreateDirectory(_cacheDir);
            return _cacheDir;
        }
    }

    private static string? NormalizeExtension(string? ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return null;
        string clean = ext.Trim().ToLowerInvariant();
        if (!clean.StartsWith('.')) clean = "." + clean;
        return clean switch
        {
            ".wave" => ".wav",
            ".oga" => ".ogg",
            ".mp4" => ".m4a",
            _ => clean
        };
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        }
        return sb.ToString();
    }
}
