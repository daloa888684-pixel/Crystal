using System.Reflection;

namespace Regression;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class ScenarioAttribute(int order, string title) : Attribute
{
    public int Order { get; } = order;
    public string Title { get; } = title;

    public static IEnumerable<(string Title, Func<string, string, CancellationToken, Task<string>> Run)> All() =>
        typeof(Scenarios).GetMethods(BindingFlags.Static | BindingFlags.Public)
            .Select(method => (Method: method, Attribute: method.GetCustomAttribute<ScenarioAttribute>()))
            .Where(entry => entry.Attribute != null)
            .OrderBy(entry => entry.Attribute!.Order)
            .ThenBy(entry => entry.Method.Name, StringComparer.Ordinal)
            .Select(entry => (entry.Attribute!.Title,
                entry.Method.CreateDelegate<Func<string, string, CancellationToken, Task<string>>>()));
}
