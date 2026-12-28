using Consent.Application.OutpatientAssessments;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// Phần riêng của phiếu sàng lọc và nhận định ban đầu ngoại trú dành cho bác sĩ (QT-KNGT/BM10, quyết định 165), theo bản giấy: bảng
/// mức nguy cơ dinh dưỡng, chế độ ăn, nhu cầu giáo dục sức khỏe khác. Đầu phiếu, thông tin người bệnh, chữ ký dùng chung.
/// </summary>
internal sealed partial class MigraDocConsentPdfRenderer
{
    private sealed partial class AssessmentLayout
    {
        /// <summary>Nền xám nhạt của tên phần, như bản giấy.</summary>
        private static readonly Color DoctorBand = Color.FromRgb(242, 242, 242);

        // ----- A.1 Mức độ nguy cơ, giải pháp dinh dưỡng -----

        private void AddDoctorNutrition()
        {
            AddHeading("A. ĐÁNH GIÁ DINH DƯỠNG ", "(NUTRITIONAL ASSESSMENT)");
            AddNumberedTitle(
                1,
                "Đánh giá mức độ nguy cơ suy dinh dưỡng và đề xuất giải pháp dinh dưỡng ",
                "(Assessment of malnutrition risk level and proposed nutritional interventions)");

            // Như phiếu điều dưỡng: chỉ in bảng của nhóm người bệnh, bệnh nhi không in phần người lớn và ngược lại.
            if (Has(OutpatientAssessmentDefinitions.NutritionGroupKey, OutpatientAssessmentDefinitions.NutritionPediatric))
            {
                AddPediatricLevels();
            }
            else
            {
                AddAdultLevels();
            }
        }

        private void AddAdultLevels()
        {
            var note = SubTitle();
            Text(note, "Dành cho người lớn ", "(For adults)", bold: true);
            var table = LevelTable([75, 105], "Giải pháp dinh dưỡng ", "(Nutritional intervention)");
            AddLevel(
                table, DoctorAssessmentDefinition.AdultLevelKey, DoctorAssessmentDefinition.LevelNone,
                "Không nguy cơ (0 điểm)\n", "No risk (0 points)",
                "Duy trì chế độ dinh dưỡng như trước đây.\n", "Maintain previous nutritional regimen");
            AddLevel(
                table, DoctorAssessmentDefinition.AdultLevelKey, DoctorAssessmentDefinition.LevelModerate,
                "Nguy cơ trung bình (1 điểm)\n", "Moderate risk (1 point)",
                "Hướng dẫn người bệnh tăng cường dinh dưỡng từ thức ăn, thức uống dinh dưỡng phù hợp.\n",
                "Advise patient to improve nutrition through appropriate foods and nutritional drinks");
            AddLevel(
                table, DoctorAssessmentDefinition.AdultLevelKey, DoctorAssessmentDefinition.LevelHigh,
                "Nguy cơ cao (2-4 điểm)\n", "High risk (2–4 points)",
                "Hướng dẫn bổ sung dinh dưỡng qua tiêu hóa phù hợp hoặc Phòng khám, tư vấn dinh dưỡng.\n",
                "Recommend appropriate enteral nutritional supplementation or referral to Nutrition Counseling Clinic");
            AddLevel(
                table, DoctorAssessmentDefinition.AdultLevelKey, DoctorAssessmentDefinition.LevelVeryHigh,
                "Nguy cơ rất cao hoặc suy dinh dưỡng nặng (> 4 điểm hoặc BMI < 16,0 hoặc > 30)\n",
                "Very high risk or severe malnutrition (> 4 points or BMI < 16.0 or > 30)",
                "Hướng dẫn người bệnh tới khám tại Phòng khám, tư vấn dinh dưỡng.\n", "Refer patient to Nutrition Counseling Clinic");
        }

        private void AddPediatricLevels()
        {
            var note = SubTitle();
            Text(
                note,
                $"Dành cho bệnh nhi (< {document.PediatricYears} tuổi) – thang điểm PNST ",
                $"(For pediatric patients (< {document.PediatricYears} years) – PNST scale)\nRiêng đối với trẻ sơ sinh (<28 ngày tuổi) sẽ dùng biểu mẫu “Phiếu sàng lọc và đánh giá dinh dưỡng bệnh nhi sơ sinh (DD-05)” (For neonates < 28 days, use “Neonatal Nutrition Screening and Assessment Form (DD-05)”)",
                bold: true);
            var table = LevelTable([80, 100], "Kế hoạch chăm sóc dinh dưỡng ", "(Nutritional care plan)");
            AddLevel(
                table, DoctorAssessmentDefinition.PediatricLevelKey, DoctorAssessmentDefinition.LevelPnstLow,
                "Thang điểm PNST có 0 – 1 yếu tố nguy cơ\n", "PNST score with 0–1 risk factor", "Kết thúc đánh giá\n", "End assessment");
            AddLevel(
                table, DoctorAssessmentDefinition.PediatricLevelKey, DoctorAssessmentDefinition.LevelPnstRisk,
                "Thang điểm PNST có ≥ 2 yếu tố nguy cơ\n", "PNST score with ≥ 2 risk factors",
                "Hướng dẫn gia đình đưa bệnh nhi tới khám tại Phòng khám, tư vấn dinh dưỡng hoặc khám chuyên khoa Dinh dưỡng nhi\n",
                "Advise family to bring child to Nutrition Counseling Clinic or Pediatric Nutrition Specialist");
        }

        private Table LevelTable(double[] widthsMm, string solution, string solutionEnglish)
        {
            var table = AddTable(widthsMm, bordered: true);
            var head = table.AddRow();
            head.KeepWith = 1;
            Centered(head.Cells[0], "Mức độ nguy cơ ", "(Risk level)", bold: true);
            Centered(head.Cells[1], solution, solutionEnglish, bold: true);
            return table;
        }

        private void AddLevel(Table table, string key, string value, string level, string levelEnglish, string solution, string solutionEnglish)
        {
            var row = table.AddRow();
            HangingOption(row.Cells[0], Has(key, value), level, levelEnglish);
            Text(row.Cells[1].AddParagraph(), solution, solutionEnglish);
        }

        // ----- A.2 Chế độ ăn -----

        private void AddDietCounseling()
        {
            AddNumberedTitle(
                2,
                "Tư vấn các chế độ ăn phù hợp bệnh lý/ kết quả tổng phân tích của người bệnh ",
                "(Dietary counseling appropriate to patient’s condition/ laboratory results)");
            var table = AddTable([32, 148], bordered: true);
            var head = table.AddRow();
            head.KeepWith = 1;
            Centered(head.Cells[0], "Không cần thiết\n", "(Not required)", bold: true);
            Centered(head.Cells[1], "Cần thiết, chọn các chế độ ăn bên dưới\n", "(Required – select applicable dietary regimen below)", bold: true);

            (string Value, string Vietnamese, string English)[] regimens =
            [
                ("leukopenia", "Chế độ ăn uống phù hợp người bệnh giảm bạch cầu hoặc suy giảm miễn dịch (ăn chín, uống sôi,...)\n",
                    "Diet suitable for patients with leukopenia or immunosuppression (well-cooked food, boiled water, etc.)"),
                ("thrombocytopenia", "Chế độ ăn uống phù hợp người bệnh giảm tiểu cầu hoặc có nguy cơ xuất huyết (hạn chế ăn uống thực phẩm có màu nâu, đỏ)\n",
                    "Diet suitable for patients with thrombocytopenia or bleeding risk (limit intake of foods with brown or red coloring)"),
                ("ironDeficiency", "Chế độ ăn uống phù hợp người bệnh thiếu sắt\n", "Diet suitable for iron deficiency"),
                ("ironOverload", "Chế độ ăn uống phù hợp người bệnh quá tải sắt\n", "Diet suitable for iron overload"),
                ("nutritionClinic", "Người bệnh cần khám thêm chuyên khoa Dinh dưỡng tại Phòng khám, tư vấn dinh dưỡng\n",
                    "Patient requires further consultation at Nutrition Counseling Clinic"),
            ];
            foreach (var (value, vietnamese, english) in regimens)
            {
                HangingOption(table.AddRow().Cells[1], Has(DoctorAssessmentDefinition.DietRegimensKey, value), vietnamese, english);
            }

            var other = Has(DoctorAssessmentDefinition.DietRegimensKey, "other");
            HangingOption(table.AddRow().Cells[1], other, "Khác, ghi rõ ", "(Other, specify)")
                .AddText($": {(other ? Value(DoctorAssessmentDefinition.DietOtherKey) : string.Empty)}");

            var notNeeded = table.Rows[1].Cells[0];
            notNeeded.MergeDown = regimens.Length;
            CenteredBox(notNeeded, Has(DoctorAssessmentDefinition.DietCounselingKey, DoctorAssessmentDefinition.NotNeeded));
        }

        // ----- B -----

        private void AddDoctorEducation()
        {
            AddHeading("B. NHU CẦU GIÁO DỤC SỨC KHỎE KHÁC ", "(OTHER HEALTH EDUCATION NEEDS)");
            var table = AddTable([66, 33, 81], bordered: true);
            var head = table.AddRow();
            head.KeepWith = 5;
            Centered(head.Cells[0], "Nội dung giáo dục sức khoẻ\n", "(Health education content)", bold: true);
            Centered(head.Cells[1], "Không cần thiết\n", "(Not required)", bold: true);
            Centered(head.Cells[2], "Cần thiết, đã thực hiện tư vấn và xử trí\n", "(Required – counseling provided and addressed)", bold: true);
            AddDoctorEducationRow(table, "eduFall", "Phòng ngừa té ngã ", "(Fall prevention)");
            AddDoctorEducationRow(table, "eduWound", "Chăm sóc vết thương ", "(Wound care)");
            AddDoctorEducationRow(table, "eduPain", "Đau ", "(Pain)");
            AddDoctorEducationRow(
                table,
                "eduNewPatient",
                "Người bệnh mới cần tư vấn tình trạng bệnh lý, tiên lượng, các biện pháp điều trị và chi phí\n",
                "(Newly diagnosed patients: counseling on disease status, prognosis, treatment options, and costs)");

            var other = table.AddRow();
            Text(other.Cells[0].AddParagraph(), "Khác\n", "(Other, specify)");
            CenteredBox(other.Cells[1], Has("eduOther", DoctorAssessmentDefinition.NotNeeded));
            Specify(
                other.Cells[2], "eduOther", DoctorAssessmentDefinition.Provided, "Ghi rõ ", "(Specify)", DoctorAssessmentDefinition.EducationOtherDetailKey);
        }

        private void AddDoctorEducationRow(Table table, string key, string vietnamese, string english)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            Text(row.Cells[0].AddParagraph(), vietnamese, english);
            CenteredBox(row.Cells[1], Has(key, DoctorAssessmentDefinition.NotNeeded));
            CenteredBox(row.Cells[2], Has(key, DoctorAssessmentDefinition.Provided));
        }

        // ----- Phần dùng chung của phiếu bác sĩ -----

        private void AddNumberedTitle(int number, string vietnamese, string english)
        {
            var title = section.AddParagraph();
            title.Format.SpaceBefore = Unit.FromPoint(5);
            title.Format.SpaceAfter = Unit.FromPoint(2);
            title.Format.KeepWithNext = true;
            title.AddFormattedText($"{number}. ", TextFormat.Bold);
            Text(title, vietnamese, english, bold: true);
        }

        private Paragraph SubTitle()
        {
            var title = section.AddParagraph();
            title.Format.Shading.Color = DoctorBand;
            title.Format.SpaceAfter = Unit.FromPoint(3);
            title.Format.KeepWithNext = true;
            return title;
        }

        /// <summary>Ô chọn mà các dòng sau thụt vào thẳng với chữ, không nằm dưới ô vuông.</summary>
        private static Paragraph HangingOption(Cell cell, bool selected, string vietnamese, string english)
        {
            var paragraph = cell.AddParagraph();
            paragraph.Format.LeftIndent = Unit.FromMillimeter(6);
            paragraph.Format.FirstLineIndent = Unit.FromMillimeter(-6);
            paragraph.Format.TabStops.AddTabStop(Unit.FromMillimeter(6));
            AddBox(paragraph, selected);
            paragraph.AddTab();
            Text(paragraph, vietnamese, english);
            return paragraph;
        }
    }
}
