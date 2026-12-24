using EasyEcs;

namespace Actors;

// An actor is an entity that answers messages addressed to its key. Each kind of actor (a shop, a bank) is one type
// that does three jobs at once, through one interface:
//   - its key component: the entity's address, a unique index (one actor per key), so a message finds it in O(1);
//   - the system group of its kind: world.Update<Shop>() runs the shop systems;
//   - the filter of that group: those systems see only the entities tagged In<Shop>.
// Nothing here is an EasyEcs feature of its own: an index, a group and a tag, declared once for every kind.

/// <summary>The tag of a kind of actor: In&lt;Shop&gt; marks the shop actors.</summary>
public struct In<TActor> : IComponent;

/// <summary>What every kind of actor is: key component, unique key, system group, and the group's filter.</summary>
public interface IActor<TSelf> : IComponent, IUniqueIndexed<TSelf>, ISystemGroup, ISystemGroupWith<In<TSelf>>
    where TSelf : struct, IActor<TSelf>, IEquatable<TSelf>;

// The key is the actor itself: [UniqueKey] on the type, and the generator writes the explicit Key. A second entity
// with a taken key throws, so a key can never have two actors.
[UniqueKey]
public readonly partial record struct Shop(long Id) : IActor<Shop>;

[UniqueKey]
public readonly partial record struct Bank(long Id) : IActor<Bank>;

// State that persists: tracked, so the host saves only the actors whose state changed.
public record struct Stock(int Items) : IComponent, ITracked;

public record struct Balance(long Coins) : IComponent, ITracked;

// State that lives only while the actor is active: not in the saved record.
public record struct Sales(int Count) : IComponent;

// What an actor of each kind starts with: a [Prefab] struct, for which the generator writes ShopKind.Prefab and
// BankKind.Prefab. A record from storage replaces the persistent part.
[Prefab]
public partial struct ShopKind
{
    public Sales Sales;
    public Stock Stock = new(5);
}

[Prefab]
public partial struct BankKind
{
    public Balance Balance;
}

/// <summary>A shop that sold out takes no orders until it restocks.</summary>
public struct Closed : IComponent;

/// <summary>The save group: world.Update&lt;Saving&gt;() lists the actors written since it last ran.</summary>
public struct Saving : ISystemGroup;

/// <summary>
/// An actor the save group found written: a pass refuses saves (EECS041), so its methods emit one record per actor
/// and the system's [Drain] method saves it once the pass has ended.
/// </summary>
public record struct Unsaved(EntityId Actor);

/// <summary>The database the save group writes to: the host's connection, never saved.</summary>
[NotSaved]
public record struct Database(Storage Storage) : ISingletonComponent;
