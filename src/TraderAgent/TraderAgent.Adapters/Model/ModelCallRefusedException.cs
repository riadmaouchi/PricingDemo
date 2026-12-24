using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Model;

public sealed class ModelCallRefusedException : Exception
{
    public ModelCallRefusedException()
    {
    }

    public ModelCallRefusedException(string message)
        : base(message)
    {
    }

    public ModelCallRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ModelCallRefusedException(AnswerEnding ending)
        : base($"The next model call was refused: {ending}.") =>
        Ending = ending;

    public AnswerEnding Ending { get; } = AnswerEnding.CutShort;
}
