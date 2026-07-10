using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Products.UpdateProduct;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// Locks in the UpdateProduct image-order validation that prevents an uploaded image from being
/// orphaned in S3 (and silently dropped from the product). Each test asserts on the specific rule
/// message key, so unrelated field defaults on the command never affect the outcome.
/// </summary>
public class UpdateProductImageValidationTests
{
    private const string DeleteAllWithNewKey = "Validation.Product.Images.DeleteAllWithNew";
    private const string NewImagesUnorderedKey = "Validation.Product.Images.NewImagesUnordered";

    private static bool HasError(UpdateProductCommand command, string key)
    {
        var validator = new UpdateProductCommandValidator(Options.Create(new ImageOptions()), new FakeLocalizer());
        return validator.Validate(command).Errors.Exists(e => e.ErrorMessage == key);
    }

    [Fact]
    public void DeleteAllImages_TogetherWithNewImages_IsRejected()
    {
        var command = new UpdateProductCommand { DeleteAllImages = true, NewImages = [new FakeFormFile()] };

        Assert.True(HasError(command, DeleteAllWithNewKey));
    }

    [Fact]
    public void DeleteAllImages_WithoutNewImages_DoesNotTriggerTheContradictionRule()
    {
        var command = new UpdateProductCommand { DeleteAllImages = true, NewImages = null };

        Assert.False(HasError(command, DeleteAllWithNewKey));
    }

    [Fact]
    public void NewImages_NotAllReferencedInOrder_IsRejected()
    {
        // Two uploads but the order references only new:0 → new:1 would upload to S3 and orphan.
        var command = new UpdateProductCommand
        {
            NewImages = [new FakeFormFile(), new FakeFormFile()],
            ImageOrder = ["new:0"],
        };

        Assert.True(HasError(command, NewImagesUnorderedKey));
    }

    [Fact]
    public void NewImages_WithNoOrderAtAll_IsRejected()
    {
        var command = new UpdateProductCommand { NewImages = [new FakeFormFile()], ImageOrder = null };

        Assert.True(HasError(command, NewImagesUnorderedKey));
    }

    [Fact]
    public void NewImages_AllReferencedInOrder_IsAllowed()
    {
        var command = new UpdateProductCommand { NewImages = [new FakeFormFile()], ImageOrder = ["new:0"] };

        Assert.False(HasError(command, NewImagesUnorderedKey));
    }
}
