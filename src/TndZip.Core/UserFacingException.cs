namespace TndZip.Core;

/// <summary>Message is shown to the user as is (Japanese). Never put a password in it.</summary>
public sealed class UserFacingException(string message, Exception? inner = null) : Exception(message, inner);
