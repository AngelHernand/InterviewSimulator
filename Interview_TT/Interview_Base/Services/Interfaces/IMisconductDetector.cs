namespace Interview_Base.Services.Interfaces;

public record MisconductResult(bool IsInappropriate, string Reason = "");

public interface IMisconductDetector
{
    MisconductResult Analyze(string message, string? previousUserMessage = null);
}
