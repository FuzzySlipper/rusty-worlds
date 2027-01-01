using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using RustyWorlds.Containers;

namespace RustyWorlds.Tests.Containers;

/// <summary>
/// Reads Worlds as it was built and finds every place in it that takes something out of the world. A new one has to be written down here, and with that
/// somebody has thought of what the history of a followed thing says then (<see cref="Histories"/>).
/// </summary>
public sealed class WaysOutTests
{
    /// <summary>What takes something out of the world: the Engine's own calls, and those of Worlds that come down to them.</summary>
    private static readonly HashSet<string> Takes =
    [
        "InventoryEdit.Consume", "InventoryEdit.DestroyUnique", "InventoryEdit.RetireOwner", "InventoryStore.Consume", "InventoryStore.DestroyUnique", "InventoryStore.RetireOwner",
        "InventoryEdit.TransferFungible", "InventoryEdit.TransferUnique", "InventoryStore.TransferFungible", "InventoryStore.TransferUnique", "InventoryEdit.MergeFungible", "InventoryStore.MergeFungible", "EntityStore.Destroy",
        "ContainerEdit.Use", "ContainerEdit.UseStack", "ContainerEdit.UseUnique", "ContainerEdit.UseUp", "ContainerEdit.Empty", "ContainerEdit.Remove", "ContainerEdit.Lift", "ItemContainers.Retire",
        "Things.Drop", "Things.Remove", "Things.Forget", "Things.LeaveOut", "Ledger.Forget", "Ledger.ForgetHerd", "Ledger.DropKept", "Roster.Depart", "Roster.Finish", "Things.kept.Remove", "Ledger.lines.Remove",
    ];

    private static readonly string[] Kept = ["Things.kept", "Ledger.lines"];

    /// <summary>Each of them, with the test that sends a followed thing through it, or why nothing goes that way.</summary>
    private static readonly Dictionary<string, string> Known = new()
    {
        // In an edit. Whatever goes through one tells its own way.
        ["ContainerEdit.UseUp"] = "every end, of one out of a heap",
        ["ContainerEdit.Use"] = "comes down to UseUp",
        ["ContainerEdit.UseStack"] = "comes down to UseUp",
        ["ContainerEdit.UseUnique"] = "every end, of a single thing",
        ["ContainerEdit.Empty"] = "changed by the game",
        ["ContainerEdit.Lift"] = "from hand to hand: it is set down again in the same edit, or it is refused",
        ["ContainerEdit.Move"] = "from hand to hand",
        ["ContainerEdit.Place"] = "from hand to hand",
        ["ContainerEdit.Rearrange"] = "what is followed joins nothing and changes places: Two_that_change_places",
        ["ContainerEdit.Remove"] = "the Engine lets go only of an owner with nothing left",
        ["ItemContainers.Retire"] = "put away: Loaded and Away",
        ["ItemContainers.Restore"] = "only what was in it when a game reads into one that is open: the net",
        // What holds things.
        ["Contents.UseUp"] = "Whoever_eats_it_is_named",
        ["Contents.IsUsedUp"] = "A_light_that_burns_down_is_burnt",
        ["Contents.Retire"] = "put away: Loaded and Away",
        ["Contents.Open"] = "somebody to own what a thing away holds, for as long as that is looked at",
        ["Contents.Close"] = "the same",
        ["Contents.For"] = "the same",
        ["Contents.GoIfEmpty"] = "nothing is left in it",
        ["Contents.Keep"] = "nothing is left in it",
        ["Contents.PutDown"] = "a new bag, when nothing went into it",
        ["Dealing.Leaves"] = "dealt to nobody, and from hand to hand",
        ["Dealing.GoesAsFar"] = "What_goes_as_far_as_it_fits",
        ["DefeatRecovery.Strip"] = "What_is_stripped_on_defeat_is_told_like_the_rest",
        ["Wearing.PutOn"] = "One_out_of_a_heap_that_is_lit",
        ["Breaks.Hit"] = "the thing broken to pieces",
        ["Things.Remove"] = "the thing removed",
        ["Things.Forget"] = "the place forgotten",
        ["Things.Leave"] = "nothing is gone: Away",
        ["Things.Drop"] = "says nothing itself: whoever calls it does",
        ["Things.Add"] = "What_can_not_be_loaded, and otherwise there was nothing yet",
        ["Things.Come"] = "What_can_not_be_loaded",
        ["Things.Restore"] = "What_can_not_be_loaded",
        ["Things.Keep"] = "it is back as its place has it, or written anew",
        // Somebody.
        ["Ledger.Forget"] = "says nothing itself: whoever calls it does",
        ["Roster.ClearBody"] = "body cleared",
        ["Roster.ClearOldest"] = "too many bodies",
        ["Roster.Remove"] = "removed",
        ["Roster.ForgetHerd"] = "the herd forgotten",
        ["Roster.Come"] = "no room",
        ["Roster.End"] = "died where nobody was",
        ["Roster.Finish"] = "body cleared, and removed, of somebody away",
        ["Roster.Depart"] = "body cleared, and removed, of somebody here",
        ["Roster.Step"] = "the same",
        ["Roster.LeaveNow"] = "nobody is gone: they are away",
        ["Roster.LeaveOut"] = "nobody is gone: they are away",
        ["Roster.Drop"] = "only the parts of somebody who is away",
        ["Roster.OpenAsKept"] = "only the parts of somebody who is away",
        // Lasting site stashes.
        ["Stashes.DamageItems"] = "a stash hit by a site hazard (HistoriesTests.A_followed_item_in_a_site_stash_ends_cleanly_when_destroyed_by_a_hazard)",
        ["Stashes.RemoveStash"] = "a stash obliterated or removed empty by a site hazard (HistoriesTests.A_followed_item_in_a_site_stash_ends_cleanly_when_destroyed_by_a_hazard)",
    };

    [Fact]
    public void Every_place_that_takes_something_out_of_the_world_is_known()
    {
        SortedDictionary<string, SortedSet<string>> found = Find();
        Assert.True(found.Count > 10, "Hardly anything was found, so this test no longer reads what is built.");
        string[] unknown = [.. found.Where(one => !Known.ContainsKey(one.Key)).Select(one => $"{one.Key} ({string.Join(", ", one.Value)})")];
        Assert.True(unknown.Length == 0, $"These take something out of the world, and no test says what the history of a followed thing says then. Send one through in HistoriesTests, and write it down here:\n{string.Join('\n', unknown)}");
        Assert.Empty(Known.Keys.Except(found.Keys));
    }

    private static SortedDictionary<string, SortedSet<string>> Find()
    {
        SortedDictionary<string, SortedSet<string>> found = new(StringComparer.Ordinal);
        using PEReader file = new(File.OpenRead(typeof(Histories).Assembly.Location));
        MetadataReader reader = file.GetMetadataReader();
        foreach (MethodDefinition method in reader.MethodDefinitions.Select(reader.GetMethodDefinition))
        {
            if (method.RelativeVirtualAddress == 0) continue;
            string by = Written(reader, method);
            HashSet<string> names = [.. Called(file.GetMethodBody(method.RelativeVirtualAddress).GetILReader()).Select(token => NameOf(reader, MetadataTokens.EntityHandle(token)))];
            // What isn't here is only a text in one of these.
            if (names.Contains(".Remove")) names.UnionWith(names.Where(Kept.Contains).Select(kept => $"{kept}.Remove").ToArray());
            foreach (string called in names)
            {
                if (!Takes.Contains(called)) continue;
                if (!found.TryGetValue(by, out SortedSet<string>? its)) found.Add(by, its = new(StringComparer.Ordinal));
                its.Add(called);
            }
        }
        return found;
    }

    /// <summary>The method somebody wrote, also when the compiler has put this part of it into one of its own.</summary>
    private static string Written(MetadataReader reader, MethodDefinition method)
    {
        string name = reader.GetString(method.Name);
        TypeDefinition type = reader.GetTypeDefinition(method.GetDeclaringType());
        while (reader.GetString(type.Name) is ['<', ..] made && !type.GetDeclaringType().IsNil)
        {
            // An iterator is a class called after its method.
            if (!name.StartsWith('<') && made.IndexOf('>') > 1) name = made;
            type = reader.GetTypeDefinition(type.GetDeclaringType());
        }
        if (name.StartsWith('<') && name.IndexOf('>') is > 1 and int ends) name = name[1..ends];
        return $"{Plain(reader.GetString(type.Name))}.{name}";
    }

    private static string NameOf(MetadataReader reader, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MethodSpecification: return NameOf(reader, reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method);
            case HandleKind.MethodDefinition:
                MethodDefinition own = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
                return $"{Plain(reader.GetString(reader.GetTypeDefinition(own.GetDeclaringType()).Name))}.{reader.GetString(own.Name)}";
            case HandleKind.FieldDefinition:
                FieldDefinition field = reader.GetFieldDefinition((FieldDefinitionHandle)handle);
                return $"{Plain(reader.GetString(reader.GetTypeDefinition(field.GetDeclaringType()).Name))}.{reader.GetString(field.Name)}";
            case HandleKind.MemberReference:
                MemberReference other = reader.GetMemberReference((MemberReferenceHandle)handle);
                string type = other.Parent.Kind == HandleKind.TypeReference ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)other.Parent).Name) : "";
                return $"{type}.{reader.GetString(other.Name)}";
            default: return "";
        }
    }

    private static string Plain(string type) => type.Split('`')[0];

    private static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes).GetFields().Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => (ushort)code.Value);

    /// <summary>Every method that a body calls or hands on, and every field it looks at.</summary>
    private static IEnumerable<int> Called(BlobReader body)
    {
        List<int> called = [];
        while (body.RemainingBytes > 0)
        {
            ushort value = body.ReadByte();
            if (value == 0xFE) value = (ushort)(0xFE00 | body.ReadByte());
            switch (Codes[value].OperandType)
            {
                case OperandType.InlineMethod or OperandType.InlineField: called.Add(body.ReadInt32()); break;
                case OperandType.InlineSwitch:
                    int targets = body.ReadInt32();
                    body.Offset += 4 * targets;
                    break;
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: body.Offset += 1; break;
                case OperandType.InlineVar: body.Offset += 2; break;
                case OperandType.InlineI8 or OperandType.InlineR: body.Offset += 8; break;
                default: body.Offset += 4; break;
            }
        }
        return called;
    }
}
