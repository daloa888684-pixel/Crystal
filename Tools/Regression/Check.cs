namespace Regression;

internal static class Check
{
    public static void That(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
