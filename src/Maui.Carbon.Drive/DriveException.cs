namespace Maui.Carbon.Drive;

/// <summary>
/// A drive command that cannot run. Its message is the whole answer: drive mode writes it as <c>error: &lt;message&gt;</c>
/// without a stack trace and skips the commands after it in the same file.
/// </summary>
public sealed class DriveException : Exception
{
    /// <summary>Creates the exception with the answer to write.</summary>
    public DriveException(string message) : base(message)
    {
    }
}
