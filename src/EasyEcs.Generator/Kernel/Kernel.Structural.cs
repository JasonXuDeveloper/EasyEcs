using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// Writes a vector loop applies apart from its stores: a structural change of the row's entity and the records of an
/// <c>Emit&lt;T&gt;</c>. A structural change under a condition (<c>if (hp.Value &lt;= 0) unit.SetDead();</c>) is the
/// condition as a lane mask, OR'ed over the method's calls of that change, turned into bits after the method's
/// statements and marked (<c>EasyEcs.MarkedRows</c>); the system applies the change to the marked rows in bulk when the
/// pass ends (<c>SetAll</c>, <c>RemoveAll</c>, <c>DisableAll</c>, <c>EnableAll</c>, <c>DestroyAll</c>). That is the
/// method's result exactly when the method cannot observe its own change: it takes no parameter of the component it
/// changes, and the value it sets is the same for every row. A destroy may also take other rows with it (a child, by a
/// target rule) before the pass reaches them: the pass asks the world first (<c>World.DestroysAlone</c>; whether the
/// method would tell, <see cref="Code.CountsRows"/>) and runs the method's own job where one could.
/// Several changes are given row by row (<c>MarkedRows.ForEach</c>), so the rows move as the method moves them: under one
/// condition the marked rows all take them (<see cref="_changes"/>), else the method runs again on them (<see cref="_replays"/>). An
/// <c>Emit&lt;T&gt;.Add(new T(x, y))</c> appends the passing rows' records, up to four lanes each (the entity's id is two),
/// side by side in row order. Every row then takes the vector form (<see cref="Code.VectorTail"/>): the rows past the last
/// whole vector are copied into a vector's worth of rows, and hardware without the loop's vectors runs the method's own
/// job instead.
/// </summary>
internal sealed partial class Kernel
{
    /// <summary>
    /// The token of the row a vector starts at, in the run: <c>(int)i</c> in the loops, the first row copied in the last
    /// vector of a run (<c>SystemGenerator.TailLoop</c>).
    /// </summary>
    internal const string Row = "\u0001Row";

    /// <summary>The Entity parameter: its uses are its id (in a record) and the changes it makes.</summary>
    private IParameterSymbol? _entity;

    /// <summary>An element loop's index read as a value (Kernel.Loops.cs): lane j is <c>Row + j</c>.</summary>
    private IParameterSymbol? _index;

    /// <summary>
    /// The index of a narrow loop is known to fit its unsigned lanes (<see cref="Lane.IndexFits"/>), and the largest
    /// index the code then assumes, which <see cref="Code.IndexTop"/> hands to the caller to guard: 0 while unused.
    /// </summary>
    private bool _indexFits;
    private long _indexTop;

    /// <summary>The Emit&lt;T&gt; parameters: the job field holding each one's list (<c>e{i}</c>), and whether its one Add was translated.</summary>
    private readonly Dictionary<IParameterSymbol, (int Index, bool Added)> _emits = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// The structural changes of the method, in its order (what <see cref="Code.StructuralChanges"/> lists): one, under
    /// any number of conditions, or several under one condition (<see cref="_changedIn"/>, the lanes that take them).
    /// </summary>
    private readonly List<Change> _changes = [];
    private string? _changedIn;

    /// <summary>
    /// The marked rows run the method itself after the pass (<c>"Replay"</c> in <see cref="Code.StructuralChanges"/>):
    /// its changes differ by condition or its value by row, and it only reads (<see cref="OnlyReads"/>), so running it
    /// again on a row it marked makes that row's changes and nothing else. Only for a method that asks
    /// (<c>SimdMode.Require</c>, <see cref="_required"/>): it wins where few rows change and costs up to twice the rows'
    /// own loop where most do, and how many do is the data's.
    /// </summary>
    private bool _replays;
    private bool _required;

    /// <summary>What a reason adds for a method that would replay if it asked.</summary>
    private string OnRequest => OnlyReads ? "; or, when about one row in ten or fewer changes, SimdMode.Require runs the method again on the rows its vector loop marks" : "";

    /// <summary>Whether every parameter is read: nothing the method does besides its changes would be done twice.</summary>
    private bool OnlyReads => _entity!.ContainingSymbol is IMethodSymbol method && _emits.Count == 0 && _reductions.Count == 0 && _optionals.Count == 0
        && _lookups.Count == 0 && method.Parameters.All(p => p.RefKind is RefKind.None or RefKind.In or RefKind.RefReadOnlyParameter);

    /// <param name="Kind">Set, Remove, Disable, Enable or Destroy.</param>
    /// <param name="Type">The component, fully qualified ("" for Destroy).</param>
    /// <param name="Value">The value a Set gives every marked row, as C# over the job's fields, else "".</param>
    /// <param name="Text">The first call, for reasons.</param>
    private sealed record Change(string Kind, string Type, string Value, string Text);

    private SemanticModel? _model;

    // Whether the method makes no structural change (Symbols.IsStable): only then may a cold branch run its rows during
    // the pass, which is frozen; a method that changes structure takes every row in the vector loop, or stays scalar.
    private bool _stable;

    /// <summary>Why a method with a change or a record stays scalar, the fix in the reason (fixable).</summary>
    private static Unsupported FixableReason(string reason) => new(reason, isFixable: true) { IsWholeMethod = true };

    /// <summary>
    /// A statement that changes the row's entity or emits a record: translated (true), or the reason it cannot be;
    /// false for any other statement.
    /// </summary>
    private bool Deferred(IOperation op)
    {
        if (_entity != null && _model != null && Symbols.StructuralChange(op, _entity, _model) is { } change)
        {
            Mark(change, op);
            return true;
        }

        if (op is IInvocationOperation { TargetMethod.Name: "Add", Instance: IParameterReferenceOperation { Parameter: var p }, Arguments.Length: 1 } add
            && _emits.TryGetValue(p, out var emit))
        {
            if (emit.Added) throw FixableReason($"it emits to '{p.Name}' twice: a vector loop emits one record per row, in row order (one Add per Emit<T>; take a second Emit<T> for the other records)");
            _emits[p] = (emit.Index, true);
            Record(p, emit.Index, add.Arguments[0].Value);
            return true;
        }

        return false;
    }

    /// <summary>A structural change of the row's entity, for the lanes of <see cref="_active"/>: marked.</summary>
    private void Mark(Symbols.EntityChange change, IOperation op)
    {
        if (change.Kind == "Other")
            throw FixableReason($"it calls '{Text(op)}': a vector loop applies one Set, Remove, Disable, Enable or Destroy of one component to the rows it marks");
        string type = change.Component?.ToDisplayString(Symbols.Fqn) ?? "";
        if (change.Component is { } component)
        {
            // The method takes the component it changes: it would see the change at once, a vector loop after the pass. It
            // sees nothing when no use of the parameter can follow the change (the writes before it are stored either way;
            // after a Remove the value is gone either way, after a Disable kept, after a Set the Set's value wins).
            foreach (var p in _components.Keys)
                if (SymbolEqualityComparer.Default.Equals(p.Type, component) && UsedAfter(p, op) is { } use)
                    throw FixableReason($"it changes {component.Name}, which it also takes as '{p.Name}', and uses '{p.Name}' after the change ('{use}'): the change would be seen at once by the method and after the pass by a vector loop; change it last, or in a [ForEach] method of its own");
            foreach (var p in _optionals.Keys)
                if (Symbols.MaybeElement(p.Type) is { } element && SymbolEqualityComparer.Default.Equals(element, component))
                    throw FixableReason($"it changes {component.Name}, which it also takes as '{p.Name}': the change would be seen at once by the method and after the pass by a vector loop; change it in a [ForEach] method of its own");
            if (change.Kind is "Set" or "Enable" && Symbols.IndexedKey(component, out bool unique) != null && unique)
                throw new Unsupported($"it gives {component.Name}, a unique key, to the rows it marks: one value would be claimed by every row") { IsWholeMethod = true };
        }

        if (!_replays && _required && OnlyReads && change.Kind == "Set" && !change.Arguments.All(IsUniform)) _replays = true;
        string value = change.Kind == "Set" && !_replays ? Value(change, op) : "";
        var marked = new Change(change.Kind, type, value, Text(op));
        // Several changes: the rows marked once, and each marked row given all of them in the method's order after the
        // pass (MarkedRows.ForEach), so every row the marks name must take every change.
        int same = _changes.FindIndex(c => c with { Text = "" } == marked with { Text = "" });
        if (_changes.Count > 0 && (_changes.Count > 1 || same < 0))
        {
            if (!_replays && (same >= 0 || _active != _changedIn))
            {
                if (_required && OnlyReads) _replays = true;
                else throw FixableReason($"it makes two structural changes under different conditions ('{_changes[0].Text}' and '{Text(op)}'): a vector loop gives the rows it marks the same changes; split the method into one [ForEach] method per condition{OnRequest}");
            }
            if (marked.Kind == "Destroy" || _changes[0].Kind == "Destroy")
                throw FixableReason($"it destroys its entity beside another structural change ('{_changes[0].Text}' and '{Text(op)}'): the destroy alone does it");
            _changes.Add(marked);
            if (_active == _changedIn) return; // marked by the change before it
            _changedIn = _active;
            Live(_active, $"__d0 |= {LiveLanes};\n");
            return;
        }

        if (same < 0) _changes.Add(marked);
        // the same change under a second condition: no other change may follow
        _changedIn = same < 0 || _replays ? _active : "";
        Live(_active, $"__d0 |= {LiveLanes};\n");
    }

    /// <summary>
    /// A use of <paramref name="p"/> that may run after <paramref name="change"/>, as text, or null: a reference after it
    /// in the body, or anywhere in a loop holding it (its next step runs after). Conservative: a use on a path that
    /// returns before (<c>if (...) { Remove(); return; } p.X = 1;</c>) counts.
    /// </summary>
    private static string? UsedAfter(IParameterSymbol p, IOperation change)
    {
        var root = change;
        IOperation? loop = null;
        while (root.Parent != null)
        {
            root = root.Parent;
            if (root is ILoopOperation && loop == null) loop = root;
        }
        foreach (var use in root.Descendants().OfType<IParameterReferenceOperation>())
            if (SymbolEqualityComparer.Default.Equals(use.Parameter, p) && !change.Syntax.Span.Contains(use.Syntax.Span)
                && (use.Syntax.SpanStart >= change.Syntax.Span.End || loop != null && loop.Syntax.Span.Contains(use.Syntax.Span)))
                return Text(use.Parent is IMemberReferenceOperation member ? member : use);
        return null;
    }

    /// <summary>The one value a Set gives every row it marks, as C# over the job's fields (computed once per run).</summary>
    private string Value(Symbols.EntityChange change, IOperation op)
    {
        var type = (INamedTypeSymbol)change.Component!;
        string t = type.ToDisplayString(Symbols.Fqn);
        foreach (var argument in change.Arguments)
            if (!IsUniform(argument))
                throw FixableReason($"'{Text(op)}' sets {type.Name} to a value that differs per row: a vector loop gives the rows it marks one value; set the tag here and the value in a [ForEach] method over the tag{OnRequest}");
        // The type's default needs no line: the job's field v0 holds it from the job's creation.
        if (!change.Generated) return IsDefault(change.Arguments[0]) ? "" : ValueText(change.Arguments[0]);
        if (change.Arguments.Length == 0) return "";
        if (change.Arguments.Any(a => a.Syntax.Parent is ArgumentSyntax { NameColon: not null }))
            throw FixableReason($"'{Text(op)}' names its arguments: write the value, {type.Name}'s constructor with its arguments in order");
        // The generated SetX(args) builds the value with the public constructor of that many parameters, or, without one,
        // sets every field in order (ComponentGenerator.SettersOf).
        string args = string.Join(", ", change.Arguments.Select(Scalar));
        var ctors = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length > 0).ToArray();
        if (ctors.Length > 0)
            return ctors.Count(c => c.Parameters.Length == change.Arguments.Length) == 1 ? $"new {t}({args})"
                : throw FixableReason($"'{Text(op)}' has an overload of its arity: write unit.Set(new {type.Name}(...))");
        var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).ToArray();
        if (fields.Length != change.Arguments.Length) throw FixableReason($"'{Text(op)}': write unit.Set(new {type.Name} {{ ... }})");
        return $"new {t} {{ {string.Join(", ", fields.Select((f, i) => $"{Symbols.MemberName(f)} = {Scalar(change.Arguments[i])}"))} }}";
    }

    /// <summary><c>default</c>, <c>default(T)</c> or <c>new T()</c> of a struct whose constructor the compiler wrote.</summary>
    private static bool IsDefault(IOperation op)
    {
        while (op is IConversionOperation { Conversion.IsIdentity: true } c) op = c.Operand;
        return op is IDefaultValueOperation
            || op is IObjectCreationOperation { Constructor: { IsImplicitlyDeclared: true }, Arguments.Length: 0, Initializer: null, Type.IsValueType: true };
    }

    /// <summary>A uniform value as C#: <c>default</c>, <c>new T(...) { ... }</c> of uniform values, or a scalar.</summary>
    private string ValueText(IOperation op)
    {
        while (op is IConversionOperation { Conversion.IsIdentity: true } c) op = c.Operand;
        switch (op)
        {
            case IDefaultValueOperation { Type: { } type }:
                return $"default({type.ToDisplayString(Symbols.Fqn)})";
            case IObjectCreationOperation { Constructor: { } ctor, Type: { } type } creation:
                var text = new StringBuilder($"new {type.ToDisplayString(Symbols.Fqn)}({string.Join(", ", creation.Arguments.OrderBy(a => a.Parameter?.Ordinal ?? 0).Select(a => Scalar(a.Value)))})");
                if (creation.Initializer is { } initializer)
                {
                    var sets = new List<string>();
                    foreach (var init in initializer.Initializers)
                        sets.Add(init is ISimpleAssignmentOperation { Target: IMemberReferenceOperation { Member: var member } } a
                            ? $"{member.Name} = {ValueText(a.Value)}" : throw FixableReason($"'{Text(init)}' in the value it sets: set the fields one by one"));
                    text.Append($" {{ {string.Join(", ", sets)} }}");
                }
                _ = ctor;
                return text.ToString();
            default:
                return Scalar(op);
        }
    }

    /// <summary>The most lanes a record of a vector loop has (Core's <c>RecordLanes.MaxFields</c>).</summary>
    private const int RecordFields = 4;

    /// <summary>
    /// <c>emit.Add(record)</c> for the lanes of <see cref="_active"/>: a vector per lane of the record (its fields, those of
    /// nested structs included), written as whole records side by side (<c>Emit.AddLanes</c>). A lane is the loop's size;
    /// beside lanes of 8 bytes the entity's id, alone in its record, is one.
    /// </summary>
    private void Record(IParameterSymbol p, int index, IOperation record)
    {
        var type = Symbols.EmitElement(p.Type)!;
        while (record is IConversionOperation { Conversion.IsIdentity: true } c) record = c.Operand;
        string?[] lanes;
        string[] types;
        string ids = ""; // the statements loading the rows' ids, needed only where a row passes
        if (_size == 8 && IdAlone(type, record))
            (lanes, types) = ([$"global::EasyEcs.RecordLanes.Ids<{Vec("long")}>(in entities, {Row})"], ["long"]);
        else if (IsLane(type)) (lanes, types) = ([Expr(record)], [Elem(type)]);
        else
        {
            var paths = RecordPaths(type, record);
            _recordIds = "";
            lanes = StructOf(record);
            (ids, _recordIds) = (_recordIds, null);
            types = paths.Select(path => Elem(path[path.Length - 1].Type)).ToArray();
        }
        _records512 |= _size == 8 && lanes.Length > 1;
        var fields = Enumerable.Range(0, RecordFields).Select(f => f < lanes.Length ? As(types[f], _mask, lanes[f]!) : "default");
        string list = $"{(index <= _components.Count ? "this." : "")}e{index}"; // this: when a column ref of the loop shares the name
        string emit = $"global::EasyEcs.Emit<{type.ToDisplayString(Symbols.Fqn)}>", records = $"(ref {list}, {lanes.Length}, {string.Join(", ", fields)}, {LiveLanes})";
        Live(_active, $"if ({LiveLanes} != {Vec(_mask)}.Zero)\n{{\n{ids}if (!{emit}.AddLanes{records})\n{emit}.AddLast{records}; // no room: the list grows\n}}\n");
    }

    /// <summary>The lanes of a record's type, or the reason a vector loop does not write it.</summary>
    private IFieldSymbol[][] RecordPaths(ITypeSymbol type, IOperation record)
    {
        string Refused(string why) => $"it emits '{Text(record)}': a vector loop emits records of one to {RecordFields} numbers of {_size} bytes{(_size == 4 ? " (an EntityId is two)" : "")}, and {why}";
        if (type is INamedTypeSymbol named && !SequentialLayout(named)) throw FixableReason(Refused($"{type.Name} sets its layout ([StructLayout] with Explicit, Pack or Size)"));
        var paths = TryPaths(type);
        if (paths == null || paths.Any(path => path.Any(f => IsInlineArray(f.Type))))
            throw FixableReason(Refused($"{type.Name} holds something else; emit the numbers, and look the rest up where the records are read"));
        if (paths.FirstOrDefault(path => !IsLane(path[path.Length - 1].Type)) is { } other)
            throw FixableReason(Refused($"{type.Name}.{Names(other)} is a {other[other.Length - 1].Type.ToDisplayString()}; give it that size, or look it up where the records are read"));
        if (paths.Length > RecordFields) throw FixableReason(Refused($"{type.Name} has {paths.Length}; emit fewer, and look the rest up where the records are read"));
        return paths;
    }

    private bool _records512; // Code.Records512

    private string? _recordIds; // not null while StructOf reads a record: there the entity's id is lanes, loaded by these statements

    /// <summary>The entity's id as two 4-byte lanes, in EntityId's memory order (Version, then Index).</summary>
    private string?[] EntityIdLanes()
    {
        string version = Temp("i"), of = Temp("i");
        _recordIds += $"global::EasyEcs.RecordLanes.Ids(in entities, {Row}, out {Vec("int")} {version}, out {Vec("int")} {of});\n";
        return [version, of];
    }

    /// <summary>Whether <paramref name="record"/> is the entity's id, or a <paramref name="type"/> of it alone (8 bytes, one lane beside lanes of 8).</summary>
    private bool IdAlone(ITypeSymbol type, IOperation record)
    {
        if (EntityId(record)) return true;
        return record is IObjectCreationOperation { Constructor: { } ctor, Arguments: [{ Value: var value }], Initializer: null } && EntityId(value)
            && type is INamedTypeSymbol named && SequentialLayout(named)
            && type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).ToArray() is [var field] && Assigns(ctor) is [{ } assigned] && Is(assigned, field);
    }

    /// <summary>The entity's id: <c>unit.Id</c>, or the handle converted to an EntityId.</summary>
    private bool EntityId(IOperation op) =>
        op is IMemberReferenceOperation { Member.Name: "Id", Instance: IParameterReferenceOperation { Parameter: var p } } && SymbolEqualityComparer.Default.Equals(p, _entity)
        || op is IConversionOperation { Operand: IParameterReferenceOperation { Parameter: var q } } && SymbolEqualityComparer.Default.Equals(q, _entity);

    /// <summary>
    /// A use of the Entity parameter the loop does not translate: the reason. Under a condition of a method that changes no
    /// structure it makes a cold branch (<see cref="Branch(System.Action, string?)"/>): the method reads the entity of the rows it runs.
    /// </summary>
    private Unsupported EntityUse(IOperation op) => new(
        $"it uses the Entity in '{Text(op)}': a vector loop takes the entity's id in a record and its own Set, Remove, Disable, Enable or Destroy; "
        + "read components as parameters (a tag as [With<T>] / [Without<T>], or a Maybe<T>)", isFixable: true) { IsWholeMethod = !_stable };

    /// <summary>
    /// Whether <paramref name="op"/> reaches through the Entity parameter: the parameter, a member of it, or a call on it
    /// (<c>e.Read&lt;T&gt;()</c>, <c>e.Has&lt;T&gt;()</c>, an extension such as a generated <c>e.HasBoss</c>).
    /// </summary>
    private bool UsesEntity(IOperation op) => _entity != null && (IsEntity(Chain(op).Root ?? op)
        || op is IInvocationOperation { Instance: { } receiver } && IsEntity(receiver)
        || op is IInvocationOperation { Instance: null, TargetMethod.IsExtensionMethod: true, Arguments: [var first, ..] } && IsEntity(first.Value)
        || op is IPropertyReferenceOperation { Instance: { } owner } && IsEntity(owner));

    /// <summary>Whether <paramref name="op"/> is the Entity parameter itself.</summary>
    private bool IsEntity(IOperation op) => _entity != null && op is IParameterReferenceOperation { Parameter: var p } && SymbolEqualityComparer.Default.Equals(p, _entity);

    /// <summary>What <see cref="Code.InOrder"/> lists.</summary>
    private readonly List<string> _testedOnce = [];

    /// <summary>
    /// After the method's statements: the checks that need all of them, and the bits of the change's mask marked.
    /// Throws the reason a method with a change or a record stays scalar.
    /// </summary>
    private void FinishChanges(IMethodSymbol method)
    {
        if (_changes.Count == 0 && !_emits.Values.Any(e => e.Added)) return;
        string what = _changes.Count > 0 ? $"'{_changes[0].Text}'" : "its records";
        if (_lookups.Count > 0)
            throw FixableReason($"it reads other entities through a Lookup<T> and applies {what} after the pass: a vector whose entities live in several tables runs the method, and every row must take the vector loop; emit in a [ForEach] method of its own");
        // Bounds that are the same for every row are tested once, before the pass (Code.InOrder), not in each vector.
        foreach (var e in _inOrder.OrderBy(e => e.Value, System.StringComparer.Ordinal))
            if (_body.Remove(e.Key) && !_testedOnce.Contains(e.Value)) _testedOnce.Add(e.Value);
        if (_testedOnce.Count > 0) _bails = _body.Contains("__bail ");
        if (_bails) throw FixableReason($"it has a branch the loop cannot express ({_cold ?? "a bound that may throw"}) and applies {what} after the pass: every row must take the vector loop; move that branch into a [ForEach] method of its own");
        if (_optionals.Count > 0) throw new Unsupported($"it takes a Maybe<T> and applies {what} after the pass: the last rows of a run take the vector loop through a copy, which an optional column has not");
        // Narrow lanes mark rows in every word (Interleaved.Lanes8 / Lanes16, Lanes.Ballot); their records have no
        // compaction of 1- or 2-byte lanes (Emit.AddLanes), and a wide component's masked words run the method.
        if (_wideOf.Count > 0 || _size < 4 && _emits.Values.Any(e => e.Added))
            throw new Unsupported($"it applies {what} after the pass with {(_wideOf.Count == 0 ? $"lanes of {_size} byte{(_size == 1 ? "" : "s")}, whose records a vector loop does not compact" : "a wide component, whose words of passing rows run the method itself")}");
        if (Symbols.IsConsume(method)) throw new Unsupported("it is [Consume] and changes structure itself: the pass destroys each row after it");
        if (_changes.Count > 0)
        {
            // The rows the change marks: one mark declares them (a mark zeroed then OR-ed once is one more operation and
            // local; a mark of a plain local is that local), several start from none.
            _body.Append($"d0.Mark(in entities, {Row}, global::EasyEcs.Lanes.Ballot(__d0));\n");
            if (!_body.DeclareOnce("__d0")) _body.Insert(0, $"var __d0 = {Vec(_mask)}.Zero; // the rows the change marks\n");
            for (int c = 0; c < _changes.Count && !_replays; c++)
                if (_changes[c].Value.Length > 0) _setup.Append($"v{c} = {_changes[c].Value};\n");
        }
    }

    /// <summary>
    /// The changes and their types for the job (<see cref="Code.StructuralChanges"/>): "Set global::Dead" (its value in
    /// the job's field v and the change's position), "SetDefault global::Dead" (the type's default, no field), "Replay" alone, or none.
    /// </summary>
    private EquatableArray<string> StructuralChanges() =>
        new(_replays ? ["Replay"] : _changes.Select(c => $"{(c is { Kind: "Set", Value.Length: 0 } ? "SetDefault" : c.Kind)} {c.Type}".TrimEnd()).ToArray());
}
