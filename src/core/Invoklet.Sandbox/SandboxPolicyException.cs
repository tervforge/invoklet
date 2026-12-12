namespace Invoklet.Sandbox;

/// <summary>A sandbox policy was given a value it cannot hold, such as a relative path or a limit of zero.</summary>
public sealed class SandboxPolicyException : ArgumentException
{
    /// <summary>The exception with the reason in <paramref name="message"/>.</summary>
    public SandboxPolicyException(string message)
        : base(message)
    {
    }
}
