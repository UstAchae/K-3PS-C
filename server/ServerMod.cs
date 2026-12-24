using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace UstAchae.K3PSC;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.ustachae.k3psc.server";
    public string Name { get; init; } = "Justachae's Third-Person Camera (server part)";
    public string Author { get; init; } = "UstAchae";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("3.0.0-dev.45");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "All rights reserved";
}

// The left eye's place on the mounts that take the PVS-14's dual dovetail adapter (the client's DovetailShoes.cs), in the
// server's items too. SPT 5.0.0 looks through each profile as it starts and moves whatever is in a slot it does not know to
// the stash. That look comes after all mods have loaded. The slot is given nothing it takes: bots' gear is made up from what
// slots take, every slot filled, and theirs would have two goggles. The client says what goes into it.
[Injectable(InjectionType.Transient, TypePriority = OnLoadOrder.Preload + 50000)]
public class LeftEyePlace(ISptLogger<LeftEyePlace> logger, TemplateTable templates) : IOnLoad
{
    private const string FirstSlot = "mod_nvg", SecondSlot = "mod_nvg_left";
    // The mount, and its new slot's own id.
    private static readonly (string Mount, string Slot)[] Mounts =
    {
        ("5a16b8a9fcdbcb00165aa6ca", "6b2cc0de5a16b8a9fcdb0002"),   // Norotos TATM
        ("689b8883b49f27df1c0873f8", "6b2cc0de689b8883b49f0002"),   // Wilcox L4 G24, coyote
    };

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        int added = 0;
        foreach ((string mount, string id) in Mounts)
        {
            if (!templates.Items.TryGetValue(new MongoId(mount), out TemplateItem? item) || item.Properties?.Slots?.ToList() is not { } slots
                || slots.Find(s => s.Name == FirstSlot) is not { } first)
            {
                logger.Error($"K-3PS-C: the mount {mount} or its slot was not found; an adapter in its left-eye place will be moved to the stash at the next start.");
                continue;
            }
            if (!slots.Exists(s => s.Name == SecondSlot))
            {
                slots.Add(first with
                {
                    Name = SecondSlot, Id = new MongoId(id),
                    Properties = new SlotProperties { Filters = [new SlotFilter { Filter = [] }] },
                });
                item.Properties.Slots = slots;
            }
            added++;
        }
        logger.Success($"K-3PS-C: the left-eye place is on {added} of {Mounts.Length} mounts.");
        return Task.CompletedTask;
    }
}
