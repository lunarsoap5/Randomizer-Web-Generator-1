namespace RarcTools.Patching;

/// <summary>Direct ISO field-map edits. Outer archive compression is preserved.</summary>
public sealed class FieldMapPatcher
{
    public const string ArchivePath = "res/FieldMap/Field0.arc";
    public const string MemberPath = "dat/portal.dat";
    private readonly IsoPatcher patcher;

    public FieldMapPatcher(IsoPatcher patcher)
    {
        this.patcher = patcher ?? throw new ArgumentNullException(nameof(patcher));
    }

    public byte[] ReadPortalData()
    {
        return patcher.ReadArchiveMember(ArchivePath, MemberPath);
    }

    public IsoPatcher.PatchResult ApplyRandomizerPortals()
    {
        return ApplyPortals(FieldMapTools.GetRandomizerPortals());
    }

    public IsoPatcher.PatchResult ApplyPortals(IReadOnlyList<dMenu_Fmap_portal_data_c.data> entries)
    {
        byte[] data = FieldMapTools.SerializePortalData(entries);
        return patcher.ModifyArchiveMember(ArchivePath, MemberPath, _ => data);
    }
}
