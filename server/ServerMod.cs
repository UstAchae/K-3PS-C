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
    public SemanticVersioning.Version Version { get; init; } = new("3.0.0-beta.1");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/UstAchae/K-3PS-C";
    public string License { get; init; } = "MIT";
}

// The dual dovetail's second shoe (the client's DovetailShoes.cs), in the server's items too. SPT 5.0.0 looks through each
// profile as it starts and moves whatever is in a slot it does not know to the stash: a PVS-14 before the left eye was
// taken off the mount at every start. That look comes after all mods have loaded. The slot is given nothing it takes: bots'
// gear is made up from what slots take, every slot filled, and theirs would have two goggles. The client says what goes in.
[Injectable(InjectionType.Transient, TypePriority = OnLoadOrder.Preload + 50000)]
public class SecondShoe(ISptLogger<SecondShoe> logger, TemplateTable templates) : IOnLoad
{
    private const string AdapterId = "5a16b93dfcdbcbcae6687261", FirstSlot = "mod_nvg", SecondSlot = "mod_nvg_left";

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (!templates.Items.TryGetValue(new MongoId(AdapterId), out TemplateItem? adapter) || adapter.Properties?.Slots?.ToList() is not { } slots
            || slots.Find(s => s.Name == FirstSlot) is not { } first)
        {
            logger.Error("K-3PS-C: the dual dovetail adapter or its slot was not found; a device before the left eye will be moved to the stash at the next start.");
            return Task.CompletedTask;
        }
        if (slots.Exists(s => s.Name == SecondSlot))
            return Task.CompletedTask;
        slots.Add(first with
        {
            Name = SecondSlot, Id = new MongoId("6b2cc0de5a16b93dfcdb0002"),
            Properties = new SlotProperties { Filters = [new SlotFilter { Filter = [] }] },
        });
        adapter.Properties.Slots = slots;
        logger.Success("K-3PS-C: the dual dovetail adapter's left-eye slot is known to the server.");
        return Task.CompletedTask;
    }
}
