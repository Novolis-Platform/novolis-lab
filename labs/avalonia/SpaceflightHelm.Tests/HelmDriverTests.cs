using SpaceflightHelm.Driver;

namespace SpaceflightHelm.Tests;

public sealed class HelmDriverTests
{
    [Test]
    public async Task Three_digital_translation_axes_are_independent()
    {
        var driver = new HelmDriver();
        driver.SetKey("W", true);
        driver.SetKey("A", true);
        driver.SetKey("R", true);
        var all = driver.Sample();
        await Assert.That(all.Translation.X).IsEqualTo(1);
        await Assert.That(all.Translation.Y).IsEqualTo(1);
        await Assert.That(all.Translation.Z).IsEqualTo(1);
        await Assert.That(all.VerticalEnable).IsTrue();

        driver.SetKey("A", false);
        var after = driver.Sample();
        await Assert.That(after.Translation.X).IsEqualTo(1);
        await Assert.That(after.Translation.Y).IsEqualTo(0);
        await Assert.That(after.Translation.Z).IsEqualTo(1);
    }

    [Test]
    public async Task Analog_z_requires_enable_and_is_order_independent()
    {
        var driver = new HelmDriver();
        var rest = driver.Sample();
        await Assert.That(rest.VerticalEnable).IsFalse();

        driver.SetPanelTranslation(0, 0, 1, verticalEnable: false, analogZ: true);
        var gated = driver.Sample();
        await Assert.That(gated.Translation.Z).IsEqualTo(0);
        await Assert.That(gated.VerticalEnable).IsFalse();

        driver.SetPanelTranslation(0, 0, 1, verticalEnable: true, analogZ: true);
        var enabled = driver.Sample();
        await Assert.That(enabled.Translation.Z).IsEqualTo(1);

        driver.SetPanelTranslation(0, 0, 0, verticalEnable: true, analogZ: true);
        driver.SetPanelTranslation(0, 0, -1, verticalEnable: true, analogZ: true);
        var reverse = driver.Sample();
        await Assert.That(reverse.Translation.Z).IsEqualTo(-1);
    }

    [Test]
    public async Task Combined_rf_keys_enable_vertical()
    {
        var driver = new HelmDriver();
        driver.SetKey("F", true);
        var sample = driver.Sample();
        await Assert.That(sample.Translation.Z).IsEqualTo(-1);
        await Assert.That(sample.VerticalEnable).IsTrue();
    }

    [Test]
    public async Task Engine_throttle_is_retained()
    {
        var driver = new HelmDriver();
        driver.SetEngineThrottle(0.4);
        driver.SetKey("W", true);
        driver.Sample();
        driver.SetKey("W", false);
        var sample = driver.Sample();
        await Assert.That(sample.EngineThrottle).IsEqualTo(0.4);
        await Assert.That(sample.Translation.X).IsEqualTo(0);
    }

    [Test]
    public async Task Focus_loss_clears_momentary_and_keeps_throttle()
    {
        var driver = new HelmDriver();
        driver.SetEngineThrottle(0.7);
        driver.SetKey("W", true);
        driver.NotifyFocusLost();
        var paused = driver.Sample();
        await Assert.That(driver.Paused).IsTrue();
        await Assert.That(paused.Translation.X).IsEqualTo(0);
        await Assert.That(paused.EngineThrottle).IsEqualTo(0.7);
        await Assert.That(driver.TryResume()).IsFalse();

        driver.NotifyFocusRestored();
        await Assert.That(driver.TryResume()).IsTrue();
        var resumed = driver.Sample();
        await Assert.That(resumed.Translation.X).IsEqualTo(0);
        await Assert.That(resumed.EngineThrottle).IsEqualTo(0.7);
    }

    [Test]
    public async Task Gains_clamp_without_wrapping()
    {
        var driver = new HelmDriver();
        driver.NudgeGain(GainChannel.Translation, 0.5);
        await Assert.That(driver.TranslationGain).IsEqualTo(1);
        driver.NudgeGain(GainChannel.Translation, -1.5);
        await Assert.That(driver.TranslationGain).IsEqualTo(0);
    }
}
