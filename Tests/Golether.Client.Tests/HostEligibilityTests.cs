using Golether.Client.ViewModels;
using Golether.Localization;

namespace Golether.Client.Tests;

/// <summary>
/// Tests of <see cref="HostEligibility"/>: the host learns why a participant cannot lead, in the words of the case.
/// </summary>
public sealed class HostEligibilityTests
{
    /// <summary>
    /// An application that does not offer to lead at all is an unsupported version; a device that offers fewer places
    /// than people says how many it holds; one with enough places can lead.
    /// </summary>
    [Fact]
    public void Refusal_TellsTheCase()
    {
        Assert.Equal(Texts.Get("ChooseHost.UnsupportedVersion"), HostEligibility.Refusal(0, 2));
        Assert.Equal(Texts.Format("ChooseHost.TooManyPeople", 3), HostEligibility.Refusal(3, 4));
        Assert.Null(HostEligibility.Refusal(3, 3));
        Assert.Null(HostEligibility.Refusal(5, 2));
    }
}
