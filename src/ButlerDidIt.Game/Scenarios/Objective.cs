using System.Text.Json;
using System.Text.Json.Serialization;

namespace ButlerDidIt.Game.Scenarios;

/// <summary>Who decides, at the end, whether a goal was pulled off (#184).</summary>
public enum GoalCheck
{
    /// <summary>The other guests vote on it: nobody else can tell whether the cocktail was excellent.</summary>
    Table,

    /// <summary>The game: this guest named the killer.</summary>
    NamesKiller,

    /// <summary>The game, for the killer only: fewer than half of the other guests named them.</summary>
    NotCaught,

    /// <summary>Lost once they reveal one of the secrets in <see cref="Objective.About"/>. Otherwise the table votes: did it stay hidden?</summary>
    KeepsSecret,

    /// <summary>The game: another guest accused one of the characters in <see cref="Objective.About"/>.</summary>
    Accused,

    /// <summary>The game: no other guest accused any of the characters in <see cref="Objective.About"/> (often the goal's own).</summary>
    NotAccused,
}

/// <summary>
/// One of a character's goals for the evening, worth a point at the end. In a scenario file it's either plain text, which
/// the table votes on, or an object when the game can tell by itself:
///
///     "objectives": [
///       "Make at least one excellent cocktail for a suspect.",
///       { "text": "Find out who killed Walt.", "check": "namesKiller" },
///       { "text": "Keep your romance with Danny quiet.", "check": "keepsSecret", "about": ["tina-danny"] }
///     ]
///
/// Plain text stays allowed because every mystery written before #184, including the ones hosts wrote with the AI and keep
/// in the database, has nothing else.
/// </summary>
[JsonConverter(typeof(ObjectiveConverter))]
public sealed class Objective
{
    public required string Text { get; init; }
    public GoalCheck Check { get; init; }

    /// <summary>What the check is about: secret ids for <see cref="GoalCheck.KeepsSecret"/>, character ids for the two about accusations.</summary>
    public List<string> About { get; init; } = [];

    /// <summary>Lets code write a goal as just its text, like the files do.</summary>
    public static implicit operator Objective(string text) => new() { Text = text };
}

/// <summary>Reads a goal written either way, and writes the short way when there's nothing more to say.</summary>
public sealed class ObjectiveConverter : JsonConverter<Objective>
{
    public override Objective Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return reader.GetString()!;
        // A class of its own, because reading Objective from in here would call this converter again, for ever.
        var full = JsonSerializer.Deserialize<Full>(ref reader, options) ?? throw new JsonException("A goal can't be null.");
        return new Objective { Text = full.Text, Check = full.Check, About = full.About ?? [] };
    }

    public override void Write(Utf8JsonWriter writer, Objective goal, JsonSerializerOptions options)
    {
        if (goal.Check == GoalCheck.Table) writer.WriteStringValue(goal.Text);
        else JsonSerializer.Serialize(writer, new Full { Text = goal.Text, Check = goal.Check, About = goal.About.Count > 0 ? goal.About : null }, options);
    }

    private sealed class Full
    {
        public required string Text { get; init; }
        public GoalCheck Check { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? About { get; init; }
    }
}
