using ServiceCentre.Application.Common.Paging;
using Shouldly;

namespace ServiceCentre.UnitTests.Application;

public class PagedQueryValidatorTests
{
    private static readonly PagedQueryValidator<PagedQuery> Validator = new(["name", "createdAt"]);

    [Fact]
    public void Default_query_is_valid() =>
        Validator.Validate(new PagedQuery()).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public void Invalid_page_or_size_fails(int page, int size) =>
        Validator.Validate(new PagedQuery { Page = page, PageSize = size }).IsValid.ShouldBeFalse();

    [Fact]
    public void Page_size_100_is_allowed() =>
        Validator.Validate(new PagedQuery { PageSize = 100 }).IsValid.ShouldBeTrue();

    [Fact]
    public void Unknown_sort_key_fails()
    {
        var result = Validator.Validate(new PagedQuery { SortBy = "hacker" });

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == nameof(PagedQuery.SortBy));
    }

    [Fact]
    public void Sort_key_is_case_insensitive() =>
        Validator.Validate(new PagedQuery { SortBy = "CreatedAt" }).IsValid.ShouldBeTrue();

    [Fact]
    public void Sort_dir_other_than_asc_desc_fails() =>
        Validator.Validate(new PagedQuery { SortDir = "up" }).IsValid.ShouldBeFalse();

    [Fact]
    public void Sort_dir_is_case_insensitive() =>
        Validator.Validate(new PagedQuery { SortDir = "DESC" }).IsValid.ShouldBeTrue();
}
