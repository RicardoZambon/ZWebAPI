namespace ZWebAPI.UnitTests.Fakes.EntitiesFake
{
    /// <summary>
    /// A list model built through its constructor, as a positional record is.
    /// </summary>
    /// <param name="ID">The identifier.</param>
    /// <param name="Name">The name.</param>
    internal record RecordListModelFake(long ID, string? Name);
}
