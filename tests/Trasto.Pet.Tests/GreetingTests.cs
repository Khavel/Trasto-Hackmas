using Trasto.Pet;
using Xunit;

namespace Trasto.Pet.Tests;
public class GreetingTests
{
    [Fact]
    public void OnlyTheGreetingYieldsToConfirmedPricing()
    {
        foreach(var scene in Enum.GetValues<Scene>())
        {
            Assert.True(Companion.LensBusy(true,scene,true));
            Assert.True(Companion.LensBusy(false,scene,true));
            Assert.False(Companion.LensBusy(false,scene,false));
            Assert.Equal(scene is not (Scene.Hello or Scene.Intro),Companion.LensBusy(true,scene,false));
        }
    }
}
