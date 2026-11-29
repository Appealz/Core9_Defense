using UnityEngine;
using Cysharp.Threading.Tasks;

public class NewTowerReward : IAutomaticReward
{
    private readonly TowerManager _towerManager;
    private readonly TowerPartData _towerPartData;

    public NewTowerReward(TowerManager towerManager, TowerPartData towerPartData)
    {
        _towerManager = towerManager;
        _towerPartData = towerPartData;
    }

    public bool CanApply()
    {
        return _towerPartData != null && _towerManager.CanPlaceNextTower();
    }

    public UniTask<bool> ApplyAsync()
    {
        return _towerManager.TryPlaceNextTowerAsync(_towerPartData);
    }

    public UniTask<bool> ApplyAutomaticallyAsync()
    {
        return ApplyAsync();
    }
}
