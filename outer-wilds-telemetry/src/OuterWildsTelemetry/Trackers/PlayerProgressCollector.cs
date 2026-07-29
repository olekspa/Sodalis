using System.Collections;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using OuterWildsTelemetry.State;

namespace OuterWildsTelemetry.Trackers;

internal sealed class PlayerProgressCollector
{
    private ShipLogManager _shipLogManager;

    public PlayerProgressSnapshot Collect(long sequence)
    {
        var snapshot = new PlayerProgressSnapshot
        {
            Sequence = sequence,
            TimestampUtc = DateTime.UtcNow,
            SaveLoaded = Safe(() => PlayerData.IsLoaded()),
        };
        if (!snapshot.SaveLoaded)
            return snapshot;

        var manager = Safe(() => StandaloneProfileManager.SharedInstance);
        var profile = manager == null
            ? null
            : SafeObject(() => manager.currentProfile);
        var profileName = ReadString(profile, "profileName");
        if (string.IsNullOrWhiteSpace(profileName))
            return snapshot;

        snapshot.ProfileDisplayName = profileName.Trim();
        snapshot.ProfileKey = CreateProfileKey(snapshot.ProfileDisplayName);

        var save = manager == null
            ? null
            : SafeObject(() => manager.currentProfileGameSave);
        if (save == null)
            return snapshot;

        snapshot.SaveVersion = ReadString(save, "version");
        snapshot.LoopCount = ReadNullableInt(save, "loopCount");
        snapshot.FullTimeLoops = ReadNullableUInt(save, "fullTimeloops");
        snapshot.KnowsLaunchCodes = SafeNullable(() => PlayerData.KnowsLaunchCodes());
        snapshot.WarpedToEye = SafeNullable(() => PlayerData.GetWarpedToTheEye());
        snapshot.ShipLogFacts = ReadFacts(save);
        snapshot.KnownSignals = ReadKnownDictionaryKeys(save, "knownSignals");
        snapshot.KnownFrequencies = ReadKnownFrequencies();
        return snapshot;
    }

    public static string Signature(PlayerProgressSnapshot snapshot)
    {
        var builder = new StringBuilder()
            .Append(snapshot.SaveLoaded).Append('|')
            .Append(snapshot.ProfileKey).Append('|')
            .Append(snapshot.SaveVersion).Append('|')
            .Append(snapshot.LoopCount).Append('|')
            .Append(snapshot.FullTimeLoops).Append('|')
            .Append(snapshot.KnowsLaunchCodes).Append('|')
            .Append(snapshot.WarpedToEye);
        foreach (var fact in snapshot.ShipLogFacts.OrderBy(item => item.FactId))
        {
            builder.Append("|f:").Append(fact.FactId)
                .Append(':').Append(fact.Read)
                .Append(':').Append(fact.RevealOrder);
        }
        foreach (var signal in snapshot.KnownSignals.OrderBy(item => item))
            builder.Append("|s:").Append(signal);
        foreach (var frequency in snapshot.KnownFrequencies.OrderBy(item => item))
            builder.Append("|q:").Append(frequency);
        return builder.ToString();
    }

    private List<RevealedShipLogFactSnapshot> ReadFacts(object save)
    {
        var facts = new List<RevealedShipLogFactSnapshot>();
        if (ReadMember(save, "shipLogFactSaves") is not IDictionary savedFacts)
            return facts;

        _shipLogManager ??= UnityEngine.Object.FindObjectOfType<ShipLogManager>();
        foreach (DictionaryEntry pair in savedFacts)
        {
            var factId = pair.Key?.ToString();
            if (string.IsNullOrWhiteSpace(factId))
                continue;

            var runtimeFact = _shipLogManager == null
                ? null
                : SafeObject(() => _shipLogManager.GetFact(factId));
            facts.Add(new RevealedShipLogFactSnapshot
            {
                FactId = factId,
                EntryId = ReadFirstString(
                    runtimeFact,
                    "entryID",
                    "entryId",
                    "_entryID",
                    "_entryId"),
                Text = ReadFirstString(runtimeFact, "text", "_text", "GetText"),
                Read = ReadNullableBool(pair.Value, "read"),
                RevealOrder = ReadNullableInt(pair.Value, "revealOrder"),
            });
        }

        return facts
            .OrderBy(item => item.RevealOrder ?? int.MaxValue)
            .ThenBy(item => item.FactId, StringComparer.Ordinal)
            .ToList();
    }

    private static List<string> ReadKnownDictionaryKeys(object save, string name)
    {
        var result = new List<string>();
        if (ReadMember(save, name) is not IDictionary dictionary)
            return result;
        foreach (DictionaryEntry pair in dictionary)
        {
            if (pair.Value is bool known && !known)
                continue;
            var value = pair.Key?.ToString();
            if (!string.IsNullOrWhiteSpace(value))
                result.Add(value);
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(item => item).ToList();
    }

    private static List<string> ReadKnownFrequencies()
    {
        var method = AccessTools.Method(typeof(PlayerData), "KnowsFrequency");
        var enumType = method?.GetParameters().FirstOrDefault()?.ParameterType;
        if (enumType == null || !enumType.IsEnum)
            return new List<string>();

        var result = new List<string>();
        foreach (var value in Enum.GetValues(enumType))
        {
            if (Safe(() => (bool)method.Invoke(null, new[] { value })))
                result.Add(value.ToString());
        }
        return result.OrderBy(item => item).ToList();
    }

    private static string CreateProfileKey(string profileName)
    {
        using var sha256 = SHA256.Create();
        return string.Concat(
            sha256.ComputeHash(
                    Encoding.UTF8.GetBytes(profileName.Trim().ToUpperInvariant()))
                .Select(value => value.ToString("x2")));
    }

    private static string ReadFirstString(object instance, params string[] names)
    {
        foreach (var name in names)
        {
            var value = ReadMember(instance, name);
            if (value is string text && !string.IsNullOrWhiteSpace(text))
                return text;
        }
        return null;
    }

    private static string ReadString(object instance, string name) =>
        ReadMember(instance, name) as string;

    private static bool? ReadNullableBool(object instance, string name) =>
        ReadMember(instance, name) is bool value ? value : null;

    private static int? ReadNullableInt(object instance, string name) =>
        ReadMember(instance, name) is int value ? value : null;

    private static uint? ReadNullableUInt(object instance, string name) =>
        ReadMember(instance, name) is uint value ? value : null;

    private static object ReadMember(object instance, string name)
    {
        if (instance == null)
            return null;
        try
        {
            var type = instance.GetType();
            var property = AccessTools.Property(type, name);
            if (property != null && property.GetIndexParameters().Length == 0)
                return property.GetValue(instance, null);
            var field = AccessTools.Field(type, name);
            if (field != null)
                return field.GetValue(instance);
            var method = AccessTools.Method(type, name, Type.EmptyTypes);
            return method?.Invoke(instance, null);
        }
        catch
        {
            return null;
        }
    }

    private static T Safe<T>(Func<T> getter)
    {
        try
        {
            return getter();
        }
        catch
        {
            return default;
        }
    }

    private static object SafeObject(Func<object> getter) => Safe(getter);

    private static T? SafeNullable<T>(Func<T> getter)
        where T : struct
    {
        try
        {
            return getter();
        }
        catch
        {
            return null;
        }
    }
}
