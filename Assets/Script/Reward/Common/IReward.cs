using Cysharp.Threading.Tasks;

public interface IReward
{
    bool CanApply();
    UniTask<bool> ApplyAsync();
}

public interface IAutomaticReward : IReward
{
    UniTask<bool> ApplyAutomaticallyAsync();
}
