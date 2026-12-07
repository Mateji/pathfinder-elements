namespace PathfinderElements.Api.Combats;

internal sealed record HitPointChange(string Operation, int Amount, int BeforeCurrent, int BeforeTemporary,
    int AfterCurrent, int AfterTemporary)
{
    internal static HitPointChange? Calculate(string operation, int amount, int current, int temporary, int maximum)
    {
        long nextCurrent = current;
        long nextTemporary = temporary;
        switch (operation)
        {
            case "damage" when amount > 0:
                var absorbed = Math.Min(temporary, amount);
                nextTemporary -= absorbed;
                nextCurrent -= amount - absorbed;
                break;
            case "heal" when amount > 0:
                nextCurrent = Math.Min(maximum, nextCurrent + amount);
                break;
            case "addTemporary" when amount > 0:
                nextTemporary += amount;
                break;
            case "removeTemporary" when amount > 0:
                nextTemporary = Math.Max(0, nextTemporary - amount);
                break;
            case "setCurrent" when amount <= maximum:
                nextCurrent = amount;
                break;
            default:
                return null;
        }
        if (nextCurrent < int.MinValue || nextTemporary > int.MaxValue)
        {
            return null;
        }
        return new(operation, amount, current, temporary, (int)nextCurrent, (int)nextTemporary);
    }
}
