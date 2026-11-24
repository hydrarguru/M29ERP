using M29.Client.Views;
using M29.Contracts;

namespace M29.Client.Tests;

public class DisplayTextTests
{
    [Fact]
    public void Roles_and_status_are_shown_in_swedish()
    {
        Assert.Equal("Anställd", DisplayText.Role(Roles.Employee));
        Assert.Equal("Admin", DisplayText.Role(Roles.Admin));
        Assert.Equal("Inaktiv", DisplayText.Active(false));
        Assert.Equal("Aktiv", DisplayText.Active(true));
    }
}
