using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.UI;

public sealed class AccountLobbyTests
{
    [Test]
    public void LobbyProgress_RefreshesAfterAnUpgradeAndWhenReturningToLobby()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Lobby.unity");
        try
        {
            LobbyView view = scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<LobbyView>(true)).First(item => item != null);
            SceneTransition transition = scene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<SceneTransition>(true)).First(item => item != null);
            Assert.That(view.IsConfigured, Is.True);
            var serialized = new SerializedObject(view);
            var combatPower = (TMP_Text)serialized.FindProperty("_accountCombatPowerText").objectReferenceValue;
            var highestWave = (TMP_Text)serialized.FindProperty("_highestWaveText").objectReferenceValue;
            var rankButton = (Button)serialized.FindProperty("_rankButton").objectReferenceValue;

            var towers = AssetDatabase.LoadAssetAtPath<TowerCatalog>("Assets/Data/Catalogs/TowerCatalog.asset");
            var wallet = new AccountProgressionTests.MemoryWallet(200);
            var upgrades = new PersistentUpgradeService(
                towers.PersistentUpgrades, wallet, new AccountProgressionTests.MemoryUpgradeStore(), towers);
            var waveProgress = new HighestWaveProgress(new AccountProgressionTests.MemoryHighestWaveStore());
            var power = new CombatPowerService(towers, upgrades);
            using var presenter = new LobbyPresenter(view, transition, power, upgrades, waveProgress);

            presenter.Show();
            Assert.That(rankButton.interactable, Is.False);
            Assert.That(combatPower.text, Is.EqualTo("100"));
            Assert.That(highestWave.text, Is.EqualTo("0"));

            presenter.Hide();
            Assert.That(upgrades.TryPurchase(PermanentUpgradeTarget.Core, TowerType.Basic,
                TowerStatType.AttackDamage, PermanentUpgradeKind.Flat), Is.True);
            Assert.That(power.TryGetAccountCombatPower(out int upgraded), Is.True);
            Assert.That(upgraded, Is.GreaterThan(100));
            Assert.That(combatPower.text, Is.EqualTo(upgraded.ToString("N0")));
            Assert.That(wallet.Balance, Is.EqualTo(100));

            waveProgress.RecordReachedWave(12);
            presenter.Show();
            Assert.That(highestWave.text, Is.EqualTo("12"));
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
