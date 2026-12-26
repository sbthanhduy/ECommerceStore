namespace Core.Exceptions;

/// <summary>A request that cannot be fulfilled. The message is shown to the user (HTTP 400).</summary>
public class BusinessRuleException(string message) : Exception(message);
