namespace TokenLedger.Entities;

public sealed record LedgerPerson(string Subject, string Name)
{
    public bool IsAnotherThan(LedgerPerson other) => Subject != other.Subject;
}
