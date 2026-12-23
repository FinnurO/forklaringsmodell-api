using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Forklaringsmodell.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class KiAnbefalingFulgt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnbefalingFulgt",
                table: "Vurderinger",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AnbefalingVurderingId",
                table: "Vurderinger",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AvvikBegrunnelseTekstId",
                table: "Vurderinger",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vurderinger_AnbefalingVurderingId",
                table: "Vurderinger",
                column: "AnbefalingVurderingId");

            migrationBuilder.CreateIndex(
                name: "IX_Vurderinger_AvvikBegrunnelseTekstId",
                table: "Vurderinger",
                column: "AvvikBegrunnelseTekstId");

            migrationBuilder.AddForeignKey(
                name: "FK_Vurderinger_FlerspraakligeTekster_AvvikBegrunnelseTekstId",
                table: "Vurderinger",
                column: "AvvikBegrunnelseTekstId",
                principalTable: "FlerspraakligeTekster",
                principalColumn: "FlerspraakligTekstId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Vurderinger_Vurderinger_AnbefalingVurderingId",
                table: "Vurderinger",
                column: "AnbefalingVurderingId",
                principalTable: "Vurderinger",
                principalColumn: "VurderingId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Vurderinger_FlerspraakligeTekster_AvvikBegrunnelseTekstId",
                table: "Vurderinger");

            migrationBuilder.DropForeignKey(
                name: "FK_Vurderinger_Vurderinger_AnbefalingVurderingId",
                table: "Vurderinger");

            migrationBuilder.DropIndex(
                name: "IX_Vurderinger_AnbefalingVurderingId",
                table: "Vurderinger");

            migrationBuilder.DropIndex(
                name: "IX_Vurderinger_AvvikBegrunnelseTekstId",
                table: "Vurderinger");

            migrationBuilder.DropColumn(
                name: "AnbefalingFulgt",
                table: "Vurderinger");

            migrationBuilder.DropColumn(
                name: "AnbefalingVurderingId",
                table: "Vurderinger");

            migrationBuilder.DropColumn(
                name: "AvvikBegrunnelseTekstId",
                table: "Vurderinger");
        }
    }
}
