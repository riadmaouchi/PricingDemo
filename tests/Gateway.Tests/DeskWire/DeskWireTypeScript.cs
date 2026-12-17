using System.Reflection;
using System.Text;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.SignalR;

namespace Gateway.Tests.DeskWire;

public sealed class DeskWireTypeScript
{
    private const int LineWidth = 120;

    private readonly NullabilityInfoContext nullability = new();
    private readonly SortedDictionary<string, Type> messages = [with(StringComparer.Ordinal)];

    public static string Of(params Type[] hubs) => new DeskWireTypeScript().Render(hubs);

    private string Render(IEnumerable<Type> hubs)
    {
        var hubDeclarations = new List<string>();
        foreach (var hub in hubs.OrderBy(hub => hub.Name, StringComparer.Ordinal))
        {
            var methods = HubMethodsOf(hub).ToList();
            hubDeclarations.Add(Declaration($"{hub.Name}Invocations", methods.Where(method => !IsStream(method)).Select(Signature)));
            hubDeclarations.Add(Declaration($"{hub.Name}Streams", methods.Where(IsStream).Select(Signature)));
        }

        var declarations = new List<string>();
        var declared = new HashSet<string>(StringComparer.Ordinal);
        while (messages.Keys.FirstOrDefault(name => !declared.Contains(name)) is { } next)
        {
            declared.Add(next);
            declarations.Add(DeclarationOf(messages[next]));
        }

        var ordered = declarations.OrderBy(NameOf, StringComparer.Ordinal).Concat(hubDeclarations);
        return string.Join("\n", ordered);
    }

    private static string NameOf(string declaration) => declaration.Split(' ', 4)[2];

    private static IEnumerable<MethodInfo> HubMethodsOf(Type hub) =>
        hub.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => !method.IsSpecialName
                && method.DeclaringType is { } declaring
                && declaring != typeof(Hub)
                && declaring.IsAssignableTo(typeof(Hub))
                && method.GetBaseDefinition().DeclaringType == declaring)
            .OrderBy(method => method.Name, StringComparer.Ordinal);

    private static bool IsStream(MethodInfo method) =>
        method.ReturnType.IsGenericType && method.ReturnType.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>);

    private (string Name, IReadOnlyList<string> Parameters, string Result) Signature(MethodInfo method)
    {
        var parameters = method.GetParameters()
            .Where(parameter => parameter.ParameterType != typeof(CancellationToken))
            .Select(parameter => $"{parameter.Name}: {TypeOf(nullability.Create(parameter))}")
            .ToList();
        var returned = nullability.Create(method.ReturnParameter);
        var result = method.ReturnType == typeof(Task)
            ? "void"
            : method.ReturnType.IsGenericType && method.ReturnType.GetGenericTypeDefinition() is var definition
                && (definition == typeof(Task<>) || definition == typeof(IAsyncEnumerable<>))
                ? TypeOf(returned.GenericTypeArguments[0])
                : TypeOf(returned);
        return (method.Name, parameters, result);
    }

    private static string Declaration(string name, IEnumerable<(string Name, IReadOnlyList<string> Parameters, string Result)> signatures)
    {
        var builder = new StringBuilder($"export type {name} = {{\n");
        foreach (var (method, parameters, result) in signatures)
        {
            var line = $"  {method}: ({string.Join(", ", parameters)}) => {result};";
            builder.Append(line.Length <= LineWidth
                ? line + "\n"
                : $"  {method}: (\n{string.Concat(parameters.Select(parameter => $"    {parameter},\n"))}  ) => {result};\n");
        }

        return builder.Append("};\n").ToString();
    }

    private string DeclarationOf(Type type)
    {
        if (type.IsEnum)
        {
            return $"export type {type.Name} = {string.Join(" | ", Enum.GetNames(type).Select(name => $"\"{name}\""))};\n";
        }

        var builder = new StringBuilder($"export type {type.Name} = {{\n");
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.SetMethod is not null).OrderBy(property => property.MetadataToken))
        {
            builder.Append($"  {property.Name}: {TypeOf(nullability.Create(property))};\n");
        }

        return builder.Append("};\n").ToString();
    }

    private string TypeOf(NullabilityInfo info)
    {
        var type = Nullable.GetUnderlyingType(info.Type) ?? info.Type;
        var rendered = type switch
        {
            _ when type == typeof(string) || type == typeof(Guid) || type == typeof(decimal) || type == typeof(DateOnly) => "string",
            _ when type == typeof(bool) => "boolean",
            _ when type == typeof(int) || type == typeof(long) || type == typeof(double) || type == typeof(byte) || type == typeof(short) => "number",
            { IsArray: true } => ArrayOf(TypeOf(info.ElementType!)),
            { IsEnum: true } or { IsClass: true } when type.Assembly == typeof(QuoteStreamMessage).Assembly => Registered(type),
            _ => throw new NotSupportedException($"{type} has no TypeScript form on the desk wire yet."),
        };
        return info.ReadState == NullabilityState.Nullable ? $"{rendered} | null" : rendered;
    }

    private static string ArrayOf(string element) => element.Contains(' ', StringComparison.Ordinal) ? $"({element})[]" : $"{element}[]";

    private string Registered(Type type)
    {
        messages.TryAdd(type.Name, type);
        return type.Name;
    }
}
