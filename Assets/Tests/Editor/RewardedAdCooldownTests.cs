using System;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class RewardedAdCooldownTests
{
    [Test]
    public void SharedCooldown_BlocksAnotherPlacementAndSurvivesRestart()
    {
        var store = new Store();
        long now = 10_000L;
        var gate = new RewardedAdCooldown(() => now, store);
        var deferred = new UniTaskCompletionSource<bool>();
        var sdk = new Provider(_ => deferred.Task);
        var adA = new CooldownRewardedAdService(sdk, gate, 180);
        var adB = new CooldownRewardedAdService(sdk, gate, 180);

        var pending = adA.ShowAsync("Continue");
        Assert.That(adB.ShowAsync("Double").GetAwaiter().GetResult(), Is.False);
        Assert.That(sdk.Requests, Is.EqualTo(1));
        Assert.That(deferred.TrySetResult(true), Is.True);
        Assert.That(deferred.TrySetResult(true), Is.False);
        Assert.That(pending.GetAwaiter().GetResult(), Is.True);
        Assert.That(adB.RemainingSeconds, Is.EqualTo(180));

        now += 179_001L;
        var restarted = new RewardedAdCooldown(() => now, store);
        Assert.That(restarted.RemainingSeconds, Is.EqualTo(1));
        Assert.That(restarted.TryBegin(), Is.False);
        now += 999L;
        Assert.That(restarted.RemainingSeconds, Is.Zero);
        Assert.That(restarted.TryBegin(), Is.True);
        restarted.End(false, 180);
        Assert.That(store.Writes, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FailedOrCanceledAd_DoesNotStartCooldown(bool canceled)
    {
        var store = new Store();
        var gate = new RewardedAdCooldown(() => 10_000L, store);
        var sdk = new Provider(_ => canceled ? throw new OperationCanceledException() : UniTask.FromResult(false));
        var service = new CooldownRewardedAdService(sdk, gate, 180);
        Assert.That(service.ShowAsync("Test").GetAwaiter().GetResult(), Is.False);
        Assert.That(service.RemainingSeconds, Is.Zero);
        Assert.That(store.Writes, Is.Zero);
        Assert.That(service.ShowAsync("Test").GetAwaiter().GetResult(), Is.False);
        Assert.That(sdk.Requests, Is.EqualTo(2));
    }

    [TestCase(1f)]
    [TestCase(2f)]
    [TestCase(3f)]
    public void TimeScale_DoesNotChangeCooldown(float scale)
    {
        float previous = Time.timeScale;
        try
        {
            Time.timeScale = scale;
            long now = 10_000L;
            var store = new Store();
            var gate = new RewardedAdCooldown(() => now, store);
            var service = new CooldownRewardedAdService(new Provider(_ => UniTask.FromResult(true)), gate, 180);
            Assert.That(service.ShowAsync("Test").GetAwaiter().GetResult(), Is.True);
            now += 60_000;
            Assert.That(service.RemainingSeconds, Is.EqualTo(120));
        }
        finally
        {
            Time.timeScale = previous;
        }
    }

    [Test]
    public void AnEmptyResultDoesNotGrantAnAdBonus()
    {
        var wallet = new AccountProgressionTests.MemoryWallet(10);
        var session = new GameEndRewardSession(wallet, 0);
        Assert.That(session.GrantBaseReward(), Is.True);
        Assert.That(session.GrantAdBonus(), Is.False);
        Assert.That(wallet.Balance, Is.EqualTo(10));
    }

    private sealed class Store : IRewardedAdCooldownStore
    {
        private long _deadline;
        public int Writes { get; private set; }
        public long LoadDeadline() => _deadline;
        public void SaveDeadline(long deadline)
        {
            _deadline = deadline;
            Writes++;
        }
    }

    private sealed class Provider : IRewardedAdService
    {
        private readonly Func<string, UniTask<bool>> _show;
        public int Requests { get; private set; }

        public Provider(Func<string, UniTask<bool>> show) => _show = show;

        public UniTask<bool> ShowAsync(string placementId)
        {
            Requests++;
            return _show(placementId);
        }
    }
}
