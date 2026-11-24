namespace TndZip.Core.Launch;

public enum LaunchVerb { Create, Extract, ExtractTo }

public sealed record LaunchRequest(LaunchVerb Verb, IReadOnlyList<string> Paths);

public static class LaunchArgs
{
    public static LaunchRequest Parse(string[] args)
    {
        if (args.Length == 0) return new(LaunchVerb.Create, []);
        var verb = args[0].ToLowerInvariant() switch
        {
            "create" => (LaunchVerb?)LaunchVerb.Create,
            "extract" => LaunchVerb.Extract,
            "extract-to" => LaunchVerb.ExtractTo,
            _ => null,
        };
        if (verb is null) return new(LaunchVerb.Create, args);
        var rest = args[1..];
        if (verb != LaunchVerb.Create && rest.Length != 1)
            throw new UserFacingException("展開する書庫を 1 つ指定してください。");
        return new(verb.Value, rest);
    }
}
