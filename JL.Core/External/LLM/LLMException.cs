namespace JL.Core.External.LLM;

public sealed class LLMException : Exception
{
    public LLMException()
    {
    }

    public LLMException(string message) : base(message)
    {
    }

    public LLMException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
