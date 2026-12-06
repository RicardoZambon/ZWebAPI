namespace ZWebAPI.Attributes
{
    /// <summary>
    /// Marks a text property of a list model as one the quick search looks in.
    /// </summary>
    /// <remarks>
    /// The quick search is the <see cref="Interfaces.IListParameters.Search"/> text a client sends
    /// with a list request. <see cref="ExtensionMethods.QueryableListExtensions"/> applies it to the
    /// properties marked with this attribute. Only <see cref="string"/> properties are searched; the
    /// attribute on any other type is ignored.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class QuickSearchAttribute : Attribute
    {
    }
}
