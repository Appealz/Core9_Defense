using System;

namespace Core9.DataTables.Editor
{
    internal static class Core9DataId
    {
        public static string ToTowerId(TowerType towerType) => towerType.ToString();

        public static bool TryParseTowerId(string towerId, out TowerType towerType)
        {
            if (Enum.TryParse(towerId, false, out towerType) &&
                Enum.IsDefined(typeof(TowerType), towerType) &&
                string.Equals(towerId, ToTowerId(towerType), StringComparison.Ordinal))
            {
                return true;
            }

            towerType = default;
            return false;
        }
    }
}
