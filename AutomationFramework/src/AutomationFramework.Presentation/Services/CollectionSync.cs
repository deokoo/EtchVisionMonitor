using System.Collections.ObjectModel;

namespace AutomationFramework.Presentation.Services;

/// <summary>按键把数据源同步到 ObservableCollection：原地更新、缺失移除、按源顺序插入，避免 Clear/Add 造成闪烁。</summary>
internal static class CollectionSync
{
    public static void Synchronize<TSource, TItem, TKey>(
        ObservableCollection<TItem> target,
        IReadOnlyList<TSource> source,
        Func<TSource, TKey> sourceKey,
        Func<TItem, TKey> itemKey,
        Func<TSource, TItem> create,
        Action<TItem, TSource> update)
        where TKey : notnull
    {
        var desired = new HashSet<TKey>();
        foreach (var item in source)
        {
            desired.Add(sourceKey(item));
        }

        for (var index = target.Count - 1; index >= 0; index--)
        {
            if (!desired.Contains(itemKey(target[index])))
            {
                target.RemoveAt(index);
            }
        }

        for (var index = 0; index < source.Count; index++)
        {
            var sourceItem = source[index];
            var key = sourceKey(sourceItem);
            var existingIndex = -1;
            for (var probe = index; probe < target.Count; probe++)
            {
                if (EqualityComparer<TKey>.Default.Equals(itemKey(target[probe]), key))
                {
                    existingIndex = probe;
                    break;
                }
            }

            if (existingIndex < 0)
            {
                target.Insert(index, create(sourceItem));
                continue;
            }

            if (existingIndex != index)
            {
                target.Move(existingIndex, index);
            }

            update(target[index], sourceItem);
        }
    }
}
