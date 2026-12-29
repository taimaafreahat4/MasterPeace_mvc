using System.Reflection;
using StockMind.Services;
using Xunit;

namespace StockMind.SellerVerification.Tests;

public sealed class VisualCatalogMatchingTests
{
    private static string[] Types(params string[] input) => (string[])typeof(CustomerProductSearchService)
        .GetMethod("ExpandProductTypes",BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,[input])!;

    [Theory]
    [InlineData("black leather jacket","jacket")]
    [InlineData("جاكيت جلد أسود","jacket")]
    [InlineData("leather bomber jacket","جاكيت")]
    [InlineData("جاكيت","jackets")]
    [InlineData("running sneakers","shoe")]
    [InlineData("فستان","dress")]
    public void Visual_descriptions_expand_to_catalog_names_in_both_languages(string description,string expected)
        => Assert.Contains(expected,Types(description));

    [Fact]
    public void Outerwear_does_not_expand_into_unrelated_black_products()
    {
        var types=Types("black leather jacket");
        Assert.DoesNotContain("bag",types);
        Assert.DoesNotContain("sunglasses",types);
        Assert.DoesNotContain("black",types);
    }

    [Fact]
    public void Empty_visual_response_does_not_invent_product_types()
        => Assert.Empty(Types());

    [Theory]
    [InlineData("Black leather jacket",6)]
    [InlineData("Red leather jacket",3)]
    [InlineData("جاكيت جلد أسود",3)]
    [InlineData("White cotton shirt",0)]
    public void Visible_material_and_color_rank_matching_products_first(string name,int expected)
    {
        var score=(int)typeof(CustomerProductSearchService).GetMethod("AttributeScore",
            BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null,[new[]{"black","leather"},name,null])!;
        Assert.Equal(expected,score);
    }

    [Fact]
    public void Multiword_type_is_kept_alongside_its_searchable_synonyms()
    {
        var types=Types("Black leather jacket","black leather jacket");
        Assert.Equal(1,types.Count(x=>x=="black leather jacket"));
        Assert.Contains("jacket",types);
    }
}
