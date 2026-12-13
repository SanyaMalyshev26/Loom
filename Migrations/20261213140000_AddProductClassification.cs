using Loom.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Loom.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261213140000_AddProductClassification")]
public partial class AddProductClassification : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Category", table: "Products", type: "TEXT",
            maxLength: 32, nullable: false, defaultValue: "");
        migrationBuilder.AddColumn<string>(name: "Gender", table: "Products", type: "TEXT",
            maxLength: 16, nullable: false, defaultValue: "unisex");
        // Существующие названия сохраняются; неизвестные категории заполняются администратором.
        migrationBuilder.Sql("""
            UPDATE "Products" SET "Category" = CASE
                WHEN lower("Name") LIKE '%уртк%' OR lower("Name") LIKE '%альто%' OR lower("Name") LIKE '%етров%' OR lower("Name") LIKE '%ухов%' THEN 'outerwear'
                WHEN lower("Name") LIKE '%жинс%' THEN 'jeans'
                WHEN lower("Name") LIKE '%рюк%' OR lower("Name") LIKE '%тан%' THEN 'trousers'
                WHEN lower("Name") LIKE '%уди%' OR lower("Name") LIKE '%витшот%' OR lower("Name") LIKE '%олстов%' THEN 'hoodies'
                WHEN lower("Name") LIKE '%утболк%' OR lower("Name") LIKE '%онгслив%' THEN 'tops'
                WHEN lower("Name") LIKE '%витер%' OR lower("Name") LIKE '%жемпер%' OR lower("Name") LIKE '%ардиган%' THEN 'knitwear'
                WHEN lower("Name") LIKE '%убашк%' THEN 'shirts'
                WHEN lower("Name") LIKE '%ель%' OR lower("Name") LIKE '%рус%' OR lower("Name") LIKE '%оксёр%' THEN 'underwear'
                WHEN lower("Name") LIKE '%оск%' THEN 'socks'
                ELSE '' END;
            """);
        // Только неизменённые товары исходного демокаталога; пользовательские товары не затрагиваются.
        migrationBuilder.Sql("""
            UPDATE "Products" SET "Gender" = CASE
                WHEN "Id" = 5 AND "Name" = 'Куртка демисезонная' THEN 'men'
                WHEN "Id" = 6 AND "Name" = 'Пальто шерстяное прямое' THEN 'women'
                WHEN "Id" = 7 AND "Name" = 'Ветровка лёгкая базовая' THEN 'men'
                WHEN "Id" = 8 AND "Name" = 'Джинсы прямого кроя' THEN 'men'
                WHEN "Id" = 9 AND "Name" = 'Джинсы свободные Wide' THEN 'women'
                WHEN "Id" = 10 AND "Name" = 'Джинсы зауженные Slim' THEN 'men'
                WHEN "Id" = 11 AND "Name" = 'Брюки чинос классические' THEN 'men'
                WHEN "Id" = 12 AND "Name" = 'Брюки прямые со стрелками' THEN 'women'
                WHEN "Id" = 13 AND "Name" = 'Брюки карго хлопковые' THEN 'men'
                WHEN "Id" = 14 AND "Name" = 'Худи оверсайз базовое' THEN 'men'
                WHEN "Id" = 15 AND "Name" = 'Свитшот с круглым вырезом' THEN 'women'
                WHEN "Id" = 16 AND "Name" = 'Толстовка на молнии' THEN 'men'
                WHEN "Id" = 17 AND "Name" = 'Футболка базовая плотная' THEN 'men'
                WHEN "Id" = 18 AND "Name" = 'Лонгслив хлопковый' THEN 'women'
                WHEN "Id" = 19 AND "Name" = 'Футболка свободного кроя' THEN 'men'
                WHEN "Id" = 20 AND "Name" = 'Свитер крупной вязки' THEN 'men'
                WHEN "Id" = 21 AND "Name" = 'Джемпер базовый тонкий' THEN 'women'
                WHEN "Id" = 22 AND "Name" = 'Кардиган на пуговицах' THEN 'men'
                WHEN "Id" = 23 AND "Name" = 'Рубашка оксфорд классическая' THEN 'men'
                WHEN "Id" = 24 AND "Name" = 'Рубашка льняная свободная' THEN 'women'
                WHEN "Id" = 25 AND "Name" = 'Рубашка фланелевая в клетку' THEN 'men'
                WHEN "Id" = 26 AND "Name" = 'Комплект нижнего белья базовый' THEN 'men'
                WHEN "Id" = 27 AND "Name" = 'Трусы-боксёры хлопковые (2 шт.)' THEN 'women'
                WHEN "Id" = 28 AND "Name" = 'Носки высокие в рубчик (3 пары)' THEN 'men'
                WHEN "Id" = 29 AND "Name" = 'Носки укороченные базовые (3 пары)' THEN 'women'
                ELSE "Gender" END
            WHERE "Id" BETWEEN 5 AND 29;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Category", table: "Products");
        migrationBuilder.DropColumn(name: "Gender", table: "Products");
    }
}
