using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISL.Infrastructure.Configurations;

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(c => c.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasOne(c => c.Parent)
            .WithMany(c => c.Children)
            .HasForeignKey(c => c.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Кореневі категорії
        builder.HasData(
            new Category { Id = 1, Name = "Дитячий світ" },
            new Category { Id = 2, Name = "Нерухомість" },
            new Category { Id = 3, Name = "Авто" },
            new Category { Id = 4, Name = "Електроніка" },
            new Category { Id = 5, Name = "Дім і сад" },
            new Category { Id = 6, Name = "Мода і стиль" },
            new Category { Id = 7, Name = "Хобі та спорт" },
            new Category { Id = 8, Name = "Тварини" },
            new Category { Id = 9, Name = "Робота" });

        // Підкатегорії
        builder.HasData(
            // Дитячий світ
            new Category { Id = 101, Name = "Коляски", ParentId = 1 },
            new Category { Id = 102, Name = "Одяг", ParentId = 1 },
            new Category { Id = 103, Name = "Іграшки", ParentId = 1 },
            new Category { Id = 104, Name = "Дитяче харчування", ParentId = 1 },
            new Category { Id = 105, Name = "Меблі", ParentId = 1 },
            // Нерухомість
            new Category { Id = 201, Name = "Квартири", ParentId = 2 },
            new Category { Id = 202, Name = "Будинки", ParentId = 2 },
            new Category { Id = 203, Name = "Оренда", ParentId = 2 },
            new Category { Id = 204, Name = "Ділянки", ParentId = 2 },
            new Category { Id = 205, Name = "Комерційна", ParentId = 2 },
            // Авто
            new Category { Id = 301, Name = "Легкові", ParentId = 3 },
            new Category { Id = 302, Name = "Вантажні", ParentId = 3 },
            new Category { Id = 303, Name = "Мото", ParentId = 3 },
            new Category { Id = 304, Name = "Запчастини", ParentId = 3 },
            new Category { Id = 305, Name = "Аксесуари", ParentId = 3 },
            // Електроніка
            new Category { Id = 401, Name = "Телефони", ParentId = 4 },
            new Category { Id = 402, Name = "Ноутбуки", ParentId = 4 },
            new Category { Id = 403, Name = "Побутова техніка", ParentId = 4 },
            new Category { Id = 404, Name = "ТВ та аудіо", ParentId = 4 },
            new Category { Id = 405, Name = "Ігри", ParentId = 4 },
            // Дім і сад
            new Category { Id = 501, Name = "Меблі", ParentId = 5 },
            new Category { Id = 502, Name = "Інструменти", ParentId = 5 },
            new Category { Id = 503, Name = "Освітлення", ParentId = 5 },
            new Category { Id = 504, Name = "Рослини", ParentId = 5 },
            new Category { Id = 505, Name = "Декор", ParentId = 5 },
            // Мода і стиль
            new Category { Id = 601, Name = "Жіночий одяг", ParentId = 6 },
            new Category { Id = 602, Name = "Чоловічий одяг", ParentId = 6 },
            new Category { Id = 603, Name = "Взуття", ParentId = 6 },
            new Category { Id = 604, Name = "Аксесуари", ParentId = 6 },
            new Category { Id = 605, Name = "Краса", ParentId = 6 },
            // Хобі та спорт
            new Category { Id = 701, Name = "Велосипеди", ParentId = 7 },
            new Category { Id = 702, Name = "Тренажери", ParentId = 7 },
            new Category { Id = 703, Name = "Туризм", ParentId = 7 },
            new Category { Id = 704, Name = "Музика", ParentId = 7 },
            new Category { Id = 705, Name = "Книги", ParentId = 7 },
            // Тварини
            new Category { Id = 801, Name = "Собаки", ParentId = 8 },
            new Category { Id = 802, Name = "Коти", ParentId = 8 },
            new Category { Id = 803, Name = "Акваріуми", ParentId = 8 },
            new Category { Id = 804, Name = "Товари для тварин", ParentId = 8 },
            // Робота
            new Category { Id = 901, Name = "Вакансії", ParentId = 9 },
            new Category { Id = 902, Name = "Резюме", ParentId = 9 },
            new Category { Id = 903, Name = "Підробіток", ParentId = 9 },
            new Category { Id = 904, Name = "Послуги", ParentId = 9 });
    }
}