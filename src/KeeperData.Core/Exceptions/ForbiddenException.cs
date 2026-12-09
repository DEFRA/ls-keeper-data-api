using System.Diagnostics.CodeAnalysis;

namespace KeeperData.Core.Exceptions;

[ExcludeFromCodeCoverage]
public sealed class ForbiddenException : DomainException
{
    public override string Title => "Forbidden";
    public ForbiddenException(string message) : base(message) { }
}