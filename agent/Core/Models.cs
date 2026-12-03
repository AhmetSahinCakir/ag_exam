using System.Text.Json.Serialization;

namespace SinavAjan.Core;

/// <summary>Answer to the UDP discovery broadcast.</summary>
public sealed class DiscoveryReply
{
    [JsonPropertyName("ip")] public string Ip { get; set; } = "";
    [JsonPropertyName("port")] public int Port { get; set; } = 8000;
    [JsonPropertyName("sinif_adi")] public string SinifAdi { get; set; } = "";
    [JsonPropertyName("ogretmen_adi")] public string OgretmenAdi { get; set; } = "";

    /// <summary>Random per server start; the same server answers with the same id on every adapter.</summary>
    [JsonPropertyName("id")] public string Id { get; set; } = "";
}

/// <summary>A teacher server the agent can talk to.</summary>
public sealed class ServerInfo
{
    public string Host { get; init; } = "";
    public int Port { get; init; } = 8000;
    public string InstanceId { get; init; } = "";
    public string SinifAdi { get; set; } = "";
    public string OgretmenAdi { get; set; } = "";
    public string RetentionNote { get; set; } = "";

    public string Key => $"{Host}:{Port}";
    public string Display => OgretmenAdi.Length > 0 ? $"Sınıf: {SinifAdi} — {OgretmenAdi}" : $"Sınıf: {SinifAdi}";
}

public sealed class InfoResponse
{
    [JsonPropertyName("sinif_adi")] public string SinifAdi { get; set; } = "";
    [JsonPropertyName("ogretmen_adi")] public string OgretmenAdi { get; set; } = "";
    [JsonPropertyName("exam_state")] public string ExamState { get; set; } = "";
    [JsonPropertyName("server_version")] public string ServerVersion { get; set; } = "";
    [JsonPropertyName("retention_note")] public string RetentionNote { get; set; } = "";
}

public sealed class LoginRequest
{
    [JsonPropertyName("numara")] public string Numara { get; set; } = "";
    [JsonPropertyName("ad")] public string Ad { get; set; } = "";
    [JsonPropertyName("soyad")] public string Soyad { get; set; } = "";
    [JsonPropertyName("hostname")] public string Hostname { get; set; } = "";
    [JsonPropertyName("mac")] public string Mac { get; set; } = "";
    [JsonPropertyName("agent_version")] public string AgentVersion { get; set; } = "";
}

/// <summary>Exam status; returned by login and by every heartbeat.</summary>
public class ExamStatus
{
    [JsonPropertyName("exam_state")] public string ExamState { get; set; } = "WAITING";
    [JsonPropertyName("exam_id")] public string ExamId { get; set; } = "";
    [JsonPropertyName("allowlist_version")] public string AllowlistVersion { get; set; } = "";
    [JsonPropertyName("server_time")] public double ServerTime { get; set; }
    [JsonPropertyName("started_at")] public double StartedAt { get; set; }

    /// <summary>Unix time at which the exam ends by itself; 0 when the teacher set no time limit.</summary>
    [JsonPropertyName("ends_at")] public double EndsAt { get; set; }

    /// <summary>Unix time of a start the teacher planned for later; 0 when nothing is planned.</summary>
    [JsonPropertyName("scheduled_at")] public double ScheduledAt { get; set; }

    /// <summary>
    /// True (heartbeat only) once the teacher's computer has this student's file in its
    /// submissions folder — also when the file got there without this program.
    /// </summary>
    [JsonPropertyName("submitted")] public bool Submitted { get; set; }
}

public sealed class LoginResponse : ExamStatus
{
    [JsonPropertyName("token")] public string Token { get; set; } = "";
    [JsonPropertyName("allowlist")] public PolicyDto Allowlist { get; set; } = new();
    [JsonPropertyName("settings")] public SettingsDto Settings { get; set; } = new();
    [JsonPropertyName("stream")] public StreamDto Stream { get; set; } = new();
    [JsonPropertyName("student")] public StudentDto Student { get; set; } = new();
}

public sealed class PolicyDto
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("patterns")] public List<string> Patterns { get; set; } = new();
    [JsonPropertyName("windows_kill")] public List<string> WindowsKill { get; set; } = new();
    [JsonPropertyName("never_kill")] public List<string> NeverKill { get; set; } = new();
    [JsonPropertyName("app_windows_only")] public bool AppWindowsOnly { get; set; } = true;
}

public sealed class SettingsDto
{
    [JsonPropertyName("foreground_tolerance_s")] public double ForegroundToleranceS { get; set; } = 5;
    [JsonPropertyName("kill_countdown_s")] public int KillCountdownS { get; set; } = 10;
    [JsonPropertyName("heartbeat_interval_s")] public double HeartbeatIntervalS { get; set; } = 2;

    /// <summary>The kind of exam; absent from servers that only know network exams.</summary>
    [JsonPropertyName("exam")] public ExamDto? Exam { get; set; }
}

/// <summary>The kind of exam as the server sends it; read through <see cref="ExamKind"/>.</summary>
public sealed class ExamDto
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("app")] public string App { get; set; } = "";
    [JsonPropertyName("app_in")] public string AppIn { get; set; } = "";
    [JsonPropertyName("extensions")] public List<string> Extensions { get; set; } = new();
    [JsonPropertyName("file_label")] public string FileLabel { get; set; } = "";
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("wait_hint")] public string WaitHint { get; set; } = "";
    [JsonPropertyName("open_hint")] public string OpenHint { get; set; } = "";
}

public sealed class StreamDto
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("user")] public string User { get; set; } = "";
    [JsonPropertyName("pass")] public string Pass { get; set; } = "";
    [JsonPropertyName("fps")] public int? Fps { get; set; }
    [JsonPropertyName("width")] public int? Width { get; set; }
    [JsonPropertyName("bitrate_kbps")] public int? BitrateKbps { get; set; }
    [JsonPropertyName("crf")] public int? Crf { get; set; }
    [JsonPropertyName("keyframe_s")] public int? KeyframeSeconds { get; set; }
}

public sealed class StudentDto
{
    [JsonPropertyName("numara")] public string Numara { get; set; } = "";
    [JsonPropertyName("ad")] public string Ad { get; set; } = "";
    [JsonPropertyName("soyad")] public string Soyad { get; set; } = "";
    [JsonPropertyName("last_sha256")] public string LastSha256 { get; set; } = "";
}

public sealed class HeartbeatRequest
{
    [JsonPropertyName("fg_process")] public string FgProcess { get; set; } = "";
    [JsonPropertyName("fg_path")] public string FgPath { get; set; } = "";
    [JsonPropertyName("fg_title")] public string FgTitle { get; set; } = "";
    [JsonPropertyName("monitors")] public int Monitors { get; set; }
    [JsonPropertyName("ffmpeg_alive")] public bool FfmpegAlive { get; set; }
    [JsonPropertyName("exam_state_seen")] public string ExamStateSeen { get; set; } = "";
}

public sealed class EventRequest
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("details")] public Dictionary<string, object?> Details { get; set; } = new();
    /// <summary>Unix time (seconds) on the student's clock when the event happened.</summary>
    [JsonPropertyName("ts")] public double Ts { get; set; }
}

public sealed class ConfigResponse
{
    [JsonPropertyName("allowlist")] public PolicyDto Allowlist { get; set; } = new();
    [JsonPropertyName("settings")] public SettingsDto Settings { get; set; } = new();
}

public sealed class SubmitResponse
{
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    [JsonPropertyName("filename")] public string Filename { get; set; } = "";
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("size")] public long Size { get; set; }

    /// <summary>The server read the stored file back from its submissions folder and it matched.</summary>
    [JsonPropertyName("verified")] public bool Verified { get; set; }

    /// <summary>The exam had already ended: the file was accepted, but recorded as handed in late.</summary>
    [JsonPropertyName("late")] public bool Late { get; set; }
}

public sealed class ErrorResponse
{
    [JsonPropertyName("error")] public string Error { get; set; } = "";
}
