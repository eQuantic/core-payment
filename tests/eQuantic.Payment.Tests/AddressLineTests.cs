using eQuantic.Payment.Models.Requests;
using Xunit;

namespace eQuantic.Payment.Tests;

/// <summary>One address line fits gateways that want the street, the number and the neighborhood apart.</summary>
public class AddressLineTests
{
    [Theory]
    [InlineData("Avenida Paulista, 1000, Bela Vista", "Avenida Paulista", "1000", "Bela Vista")]
    [InlineData("Avenida Paulista, 1000 - Bela Vista", "Avenida Paulista", "1000", "Bela Vista")]
    [InlineData("Avenida Paulista - 1000 - Bela Vista", "Avenida Paulista", "1000", "Bela Vista")]
    [InlineData("  Rua Fidêncio Ramos ,  308A ,  Vila Olímpia ", "Rua Fidêncio Ramos", "308A", "Vila Olímpia")]
    [InlineData("Avenida Paulista, 1000", "Avenida Paulista", "1000", null)]
    [InlineData("Avenida Paulista, Bela Vista", "Avenida Paulista", null, "Bela Vista")]
    [InlineData("Rua das Flores", "Rua das Flores", null, null)]
    // Written by code that had no number to put in.
    [InlineData("Rua das Flores, ", "Rua das Flores", null, null)]
    [InlineData("Rua das Flores - ", "Rua das Flores", null, null)]
    [InlineData(" , ", "", null, null)]
    [InlineData("Rua das Flores, s/nº, Centro", "Rua das Flores", "S/N", "Centro")]
    [InlineData("Rua das Flores, SN, Centro", "Rua das Flores", "S/N", "Centro")]
    // A street named after a day, and one whose name has a hyphen.
    [InlineData("25 de Março, 500, Centro", "25 de Março", "500", "Centro")]
    [InlineData("Rua Porto-Alegre, 12, Jardim Itu-Sabará", "Rua Porto-Alegre", "12", "Jardim Itu-Sabará")]
    // As Pagar.me orders it, with the number first.
    [InlineData("375, Avenida General Justo, Centro", "Avenida General Justo", "375", "Centro")]
    [InlineData("Avenida Paulista, 1000, Conjunto 12, Bela Vista", "Avenida Paulista", "1000", "Conjunto 12, Bela Vista")]
    public void A_line_gives_the_street_the_number_and_the_neighborhood(string line, string street, string? number, string? neighborhood)
    {
        var address = new AddressRequest { Line1 = line, City = "São Paulo", State = "SP", ZipCode = "01310-100" };

        Assert.Equal(street, address.Street);
        Assert.Equal(number, address.Number);
        Assert.Equal(neighborhood, address.Neighborhood);
        Assert.Equal(number ?? "S/N", address.NumberOrNone);
    }

    [Fact]
    public void An_empty_line_has_no_parts()
    {
        var address = new AddressRequest { Line1 = "", City = "São Paulo", State = "SP", ZipCode = "01310-100" };

        Assert.Equal("", address.Street);
        Assert.Null(address.Number);
        Assert.Null(address.Neighborhood);
    }
}
