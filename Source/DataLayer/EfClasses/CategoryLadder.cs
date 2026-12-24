using Dinah.Core;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace DataLayer;

public class CategoryLadder : IEquatable<CategoryLadder>
{
	internal int CategoryLadderId { get; private set; }

	/// <summary>Link rows to the ladder's categories. Each row stores the category's position in the ladder.</summary>
	internal List<CategoryLadderCategory> CategoriesLink { get; private set; } = new();

	// Ordered view of CategoriesLink. It is rebuilt only when the number of links changes: the constructor
	// fills them all at once and EF adds them while materializing, after which the order is fixed.
	private int _orderedLinkCount = -1;
	private Category[]? _orderedCategories;
	private string[]? _orderedCategoryIds;
	private ReadOnlyCollection<Category>? _categoriesReadOnly;
	private int _hashCode;
	private bool _hashCodeComputed;

	private void ensureOrdered()
	{
		if (_orderedCategories is not null && _orderedLinkCount == CategoriesLink.Count)
			return;

		_orderedCategories = CategoriesLink.OrderBy(link => link.Position).Select(link => link.Category).ToArray();
		_orderedCategoryIds = _orderedCategories.Select(category => category.AudibleCategoryId).ToArray();
		_categoriesReadOnly = Array.AsReadOnly(_orderedCategories);
		_orderedLinkCount = CategoriesLink.Count;
		_hashCodeComputed = false;
	}

	/// <summary>The ladder's categories ordered by their persisted <see cref="CategoryLadderCategory.Position"/>, from broadest to deepest.</summary>
	public ReadOnlyCollection<Category> Categories
	{
		get
		{
			ensureOrdered();
			return _categoriesReadOnly!;
		}
	}

	/// <summary>The ladder's categories in order, as their Audible ids. This ordered list is the ladder's identity.</summary>
	internal string[] OrderedCategoryIds
	{
		get
		{
			ensureOrdered();
			return _orderedCategoryIds!;
		}
	}

	private readonly HashSet<BookCategory>? _booksLink;
	public IEnumerable<BookCategory>? BooksLink => _booksLink?.ToList();

	private CategoryLadder() { }
	public CategoryLadder(List<Category> categories)
	{
		ArgumentValidator.EnsureNotNull(categories, nameof(categories));
		ArgumentValidator.EnsureGreaterThan(categories.Count, nameof(categories), 0);
		if (categories.Distinct().Count() != categories.Count)
			throw new ArgumentException("A category ladder cannot list the same category more than once.", nameof(categories));
		_booksLink = new HashSet<BookCategory>();
		CategoriesLink = categories.Select((category, position) => new CategoryLadderCategory(this, category, position)).ToList();
	}

	public override int GetHashCode()
	{
		ensureOrdered();
		if (!_hashCodeComputed)
		{
			HashCode hashCode = default;
			foreach (var id in _orderedCategoryIds!)
				hashCode.Add(id);
			_hashCode = hashCode.ToHashCode();
			_hashCodeComputed = true;
		}
		return _hashCode;
	}

	public bool Equals(CategoryLadder? other)
		=> other is not null
		&& OrderedCategoryIds.AsSpan().SequenceEqual(other.OrderedCategoryIds);

	public bool Equals(IEnumerable<string?>? categoryIds)
		=> categoryIds is not null
		&& OrderedCategoryIds.SequenceEqual(categoryIds);

	public override bool Equals(object? obj)
		=> obj is CategoryLadder other && Equals(other);

	public override string ToString() => string.Join(" > ", Categories.Select(c => c.Name));
}