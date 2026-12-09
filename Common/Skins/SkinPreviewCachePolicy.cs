using System;
using System.Collections.Generic;

namespace customskin.Common.Skins
{
	/// <summary>Bounds UI thumbnail textures without coupling cache ordering to graphics resources.</summary>
	public sealed class SkinPreviewCachePolicy
	{
		private readonly int capacity;
		private readonly LinkedList<string> order = new();
		private readonly Dictionary<string, LinkedListNode<string>> entries = new(StringComparer.Ordinal);
		public int Count => entries.Count;

		public SkinPreviewCachePolicy(int capacity)
		{
			if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
			this.capacity = capacity;
		}

		public string? Touch(string key)
		{
			ArgumentNullException.ThrowIfNull(key);
			if (entries.TryGetValue(key, out LinkedListNode<string>? current))
			{
				order.Remove(current);
				order.AddLast(current);
				return null;
			}
			string? evicted = null;
			if (entries.Count == capacity)
			{
				evicted = order.First!.Value;
				Remove(evicted);
			}
			entries.Add(key, order.AddLast(key));
			return evicted;
		}

		public void Remove(string key)
		{
			if (entries.Remove(key, out LinkedListNode<string>? node)) order.Remove(node);
		}

		public void Clear()
		{
			entries.Clear(); order.Clear();
		}
	}
}
