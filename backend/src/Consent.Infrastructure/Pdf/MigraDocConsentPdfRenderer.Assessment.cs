using System.Globalization;
using System.Text.Json.Nodes;
using Consent.Application.ConsentForms;
using Consent.Application.ConsentTemplates;
using Consent.Application.OutpatientAssessments;
using Consent.Domain.OutpatientAssessments;
using Consent.Domain.Patients;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace Consent.Infrastructure.Pdf;

/// <summary>
/// Bản in phiếu sàng lọc và nhận định ban đầu ngoại trú (QT-KNGT/BM10, quyết định 141), trình bày như bản giấy của bệnh viện:
/// cùng khổ lề, thứ tự mục, bảng, ô đánh dấu. Chữ trên phiếu là chữ của bản giấy nên nằm ở đây; câu trả lời lấy theo khóa của nội
/// dung phiếu (<see cref="OutpatientAssessmentDefinitions"/>). Phiếu dành cho bác sĩ (quyết định 165): phần riêng ở file Doctor. Ban hành lần mới có bố cục khác thì thêm bố cục theo phiên bản.
/// </summary>
internal sealed partial class MigraDocConsentPdfRenderer
{
    /// <summary>
    /// Cỡ chữ của phiếu: cỡ 11,5 như bản giấy; câu trả lời dài làm phiếu quá <see cref="AssessmentMaxPages"/> trang thì thu nhỏ dần.
    /// </summary>
    internal static readonly double[] AssessmentFontSizes = [11.5, 11, 10.5, 10, 9.5];

    /// <summary>Bản giấy có hai trang (một tờ, hai mặt).</summary>
    private const int AssessmentMaxPages = 2;

    private const double AssessmentWidthMm = 180;

    private static byte[] RenderAssessment(ConsentPdfDocument document)
    {
        for (var i = 0; ; i++)
        {
            var pdf = new Document();
            pdf.Info.Title = $"{document.TemplateCode} – {document.FormNo}";
            pdf.Info.Subject = Flatten(document.Definition.Title);
            DefineStyles(pdf);
            AddAssessment(pdf, document, AssessmentFontSizes[i]);
            var renderer = new PdfDocumentRenderer { Document = pdf };
            renderer.RenderDocument();
            if (renderer.PdfDocument.PageCount > AssessmentMaxPages && i < AssessmentFontSizes.Length - 1)
            {
                continue;
            }

            using var stream = new MemoryStream();
            renderer.PdfDocument.Save(stream, false);
            return stream.ToArray();
        }
    }

    private static void AddAssessment(Document pdf, ConsentPdfDocument document, double fontSize)
    {
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Size = fontSize;
        normal.ParagraphFormat.SpaceAfter = 0;
        var section = pdf.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromMillimeter(12);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(15);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(20);
        section.PageSetup.RightMargin = Unit.FromMillimeter(10);
        section.PageSetup.HeaderDistance = Unit.FromMillimeter(5);
        section.PageSetup.FooterDistance = Unit.FromMillimeter(6);
        AddPreviewNotice(section, document);
        new AssessmentLayout(section, document, fontSize).Add();
        AddFooter(section, document, AssessmentWidthMm);
    }

    private sealed partial class AssessmentLayout(Section section, ConsentPdfDocument document, double fontSize)
    {
        /// <summary>Màu tiếng Anh, màu kẻ bảng của bản giấy.</summary>
        private static readonly Color Blue = new(0x02, 0x41, 0x82);
        private static readonly Color Line = new(0xA6, 0xA6, 0xA6);

        /// <summary>Chỗ in chữ ký điều dưỡng, bác sĩ (kể cả khung): chữ ký không đẩy phiếu sang trang thứ ba.</summary>
        private const double SignatureHeightMm = 18;
        private const double SignatureWidthMm = 48;

        private readonly JsonObject data = document.Data;

        private bool IsDoctor => document.AssessmentKind == OutpatientAssessmentKind.Doctor;

        public void Add()
        {
            AddHead();
            AddPatientBlock();
            if (IsDoctor)
            {
                AddDoctorNutrition();
                AddDietCounseling();
                AddDoctorEducation();
                AddStaffSignature();
                return;
            }

            AddFallRisk();
            AddInfection();
            AddEvaluation();
            AddNutrition();
            AddEducation();
            AddStaffSignature();
        }

        // ----- Đầu phiếu, thông tin người bệnh -----

        private void AddHead()
        {
            var row = AddTable([22, 119, 39], bordered: false).AddRow();
            row.BottomPadding = Unit.FromMillimeter(3);
            if (document.Logo is { } logo && CanDecode(logo))
            {
                AddLogo(row.Cells[0], logo, 20, 13, alignWithTextOfSize: 0);
            }
            else
            {
                var name = row.Cells[0].AddParagraph();
                name.Format.Font.Size = 7;
                name.Format.Alignment = ParagraphAlignment.Center;
                name.AddFormattedText(document.Hospital.Name.ToUpper(Vietnamese), TextFormat.Bold);
            }

            var title = row.Cells[1].AddParagraph();
            title.Format.Alignment = ParagraphAlignment.Center;
            title.Format.Font.Size = 11.5;
            title.AddFormattedText(
                $"PHIẾU SÀNG LỌC VÀ NHẬN ĐỊNH BAN ĐẦU NGOẠI TRÚ\n(Dành cho {(IsDoctor ? "bác sĩ" : "điều dưỡng")})", TextFormat.Bold);
            var when = row.Cells[1].AddParagraph("Thực hiện khi người bệnh KHÔNG CÓ dấu hiệu bất thường cần cấp cứu");
            when.Format.Alignment = ParagraphAlignment.Center;
            when.Format.Font.Size = 9.5;
            var english = row.Cells[1].AddParagraph();
            english.Format.Alignment = ParagraphAlignment.Center;
            english.Format.Font.Size = 11;
            English(english, $"OUTPATIENT SCREENING AND INITIAL ASSESSMENT FORM\n(For {(IsDoctor ? "doctors" : "nurses")}) ", bold: true);
            English(english, "Apply when the patient shows NO emergency warning signs").Size = 9.5;

            if (document.Definition.DocumentControl is { } control)
            {
                var box = row.Cells[2].AddParagraph();
                box.Format.Font.Size = 7.5;
                Text(box, "Mã số ", "(Code)");
                box.AddText($": {control.Code}\n");
                Text(box, "Lần ban hành ", "(Issue No)");
                box.AddText($": {control.IssueNo}\n");
                Text(box, "Ngày hiệu lực ", "(Effective Date)");
                box.AddText($": {control.EffectiveDate}");
            }
        }

        private void AddPatientBlock()
        {
            var patient = document.Patient;
            var name = PatientLine();
            Text(name, "Họ và tên người bệnh ", "(Patient’s full name)");
            name.AddText(": ");
            name.AddFormattedText(patient.FullName.ToUpper(Vietnamese), TextFormat.Bold);
            var birth = PatientLine();
            birth.Format.TabStops.AddTabStop(Unit.FromMillimeter(85));
            Text(birth, "Ngày tháng năm sinh ", "(Date of birth)");
            birth.AddText($": {patient.DateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}");
            birth.AddTab();
            Text(birth, "Giới tính ", "(Gender)");
            birth.AddText(": ");
            Option(birth, patient.Gender == Gender.Male, "Nam ", "(Male)");
            birth.AddText(InlineGap);
            Option(birth, patient.Gender == Gender.Female, "Nữ ", "(Female)");
            var address = PatientLine();
            Text(address, "Địa chỉ ", "(Address)");
            address.AddText($": {patient.Address}");
        }

        private Paragraph PatientLine()
        {
            var line = section.AddParagraph();
            line.Format.SpaceAfter = Unit.FromPoint(2);
            return line;
        }

        // ----- A, B -----

        private void AddFallRisk()
        {
            AddHeading("A – SÀNG LỌC NGUY CƠ TÉ NGÃ BẰNG CDC STEADI ", "(FALL RISK SCREENING)");
            var table = AddTable([7, 121, 25, 27], bordered: false);
            AddFallQuestion(table, 1, "fallUnsteady", "Người bệnh có cảm thấy mất thăng bằng khi đứng hoặc đi không?", "Does the patient feel unsteady when standing or walking?");
            AddFallQuestion(table, 2, "fallHistory", "Người bệnh có bị té ngã trong một năm qua không?", "Has the patient fallen in the past year?");
            AddFallQuestion(table, 3, "fallWorried", "Người bệnh có lo lắng về việc bị té ngã không?", "Is the patient worried about falling?");
            var row = table.AddRow();
            row.Cells[0].MergeRight = 3;
            row.Cells[0].AddParagraph("Nếu trả lời là “CÓ”, thực hiện hành động can thiệp:");
            Option(row.Cells[0].AddParagraph(), Has("fallInterventions", "mobilityAid"), "Cung cấp dụng cụ hỗ trợ di chuyển ", "(Provide mobility aid devices)");
            Option(
                row.Cells[0].AddParagraph(),
                Has("fallInterventions", "assistAmbulation"),
                "Trợ giúp người bệnh di chuyển, đi lại nếu người bệnh không có thân nhân người bệnh đi theo ",
                "(Assist the patient with ambulation if not accompanied by a caregiver)");
        }

        private void AddFallQuestion(Table table, int number, string key, string vietnamese, string english)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            row.Cells[0].AddParagraph($"{number}.");
            Text(row.Cells[1].AddParagraph(), vietnamese + "\n", english);
            Option(row.Cells[2].AddParagraph(), Has(key, "yes"), "Có/ ", "Yes");
            Option(row.Cells[3].AddParagraph(), Has(key, "no"), "Không/ ", "No");
        }

        private void AddInfection()
        {
            AddHeading("B – SÀNG LỌC BỆNH LÂY NHIỄM (DÀNH CHO NHỮNG BỆNH TẠO THÀNH DỊCH)\n", "INFECTIOUS DISEASE SCREENING (FOR EPIDEMIC-PRONE DISEASES)");
            var table = AddTable([7, 31, 108, 16, 18], bordered: false);
            var head = table.AddRow();
            head.Cells[0].MergeRight = 1;
            Centered(head.Cells[0], "Phân loại\n", "(Classification)", bold: true);
            Centered(head.Cells[2], "Tiêu chí\n", "(Criteria)", bold: true);
            Centered(head.Cells[3], "Có\n", "(Yes)", bold: true);
            Centered(head.Cells[4], "Không\n", "(No)", bold: true);
            var symptoms = AddInfectionRow(
                table, 1, "infectionSymptoms", "Sốt kèm ho, đau họng, nổi mẩn hoặc mệt mỏi, đau đầu,...\n", "(Fever with cough, sore throat, rash, fatigue, headache, etc.)");
            Centered(symptoms.Cells[1], "Triệu chứng\n", "(Symptoms)", bold: true);
            var note = table.AddRow();
            note.Cells[0].MergeRight = 4;
            var text = note.Cells[0].AddParagraph();
            text.AddFormattedText("Nếu “CÓ” câu 1 thì tiếp tục điền câu 2, 3 ", TextFormat.Bold);
            English(text, "(If “YES” to Question 1, continue with Questions 2-3)", bold: true);
            var epidemiology = AddInfectionRow(
                table,
                2,
                "infectionEpidemiology",
                "Có yếu tố dịch tễ hay tiếp xúc với người đi từ vùng dịch trong vòng 15 ngày\n",
                "(History of exposure or contact with individuals from epidemic areas within the past 15 days)");
            epidemiology.Cells[1].MergeDown = 1;
            Centered(epidemiology.Cells[1], "Dịch tễ\n", "(Epidemiology)", bold: true);
            AddInfectionRow(
                table,
                3,
                "infectionCloseContact",
                "Tiếp xúc gần với người có từ 3 triệu chứng sốt, ho, khó thở, mệt mỏi,...\n",
                "(Close contact with a person presenting ≥3 symptoms: fever, cough, dyspnea, fatigue, etc.)");

            var row = table.AddRow();
            row.Cells[0].MergeRight = 4;
            row.Cells[0].AddParagraph("Biện pháp can thiệp tương ứng");
            var clinic = row.Cells[0].AddParagraph();
            clinic.Format.Alignment = ParagraphAlignment.Justify;
            Box(clinic, Has("infectionIntervention", "screeningClinic"));
            clinic.AddFormattedText("Chuyển người bệnh đến phòng khám sàng lọc,", TextFormat.Bold);
            clinic.AddText(" nếu chọn có ");
            clinic.AddFormattedText("yếu tố nguy cơ dịch tễ kèm ít nhất 01 triệu chứng", TextFormat.Underline);
            clinic.AddText(" HOẶC có ");
            clinic.AddFormattedText("từ 03 triệu chứng", TextFormat.Underline);
            clinic.AddText(" ");
            English(
                clinic,
                "(Refer the patient to the screening clinic if an epidemiological risk factor is selected along with at least 1 symptom, OR if there are 3 or more symptoms.)");
            var mask = row.Cells[0].AddParagraph();
            mask.Format.Alignment = ParagraphAlignment.Justify;
            Box(mask, Has("infectionIntervention", "maskAndContinue"));
            mask.AddFormattedText("Hướng dẫn người bệnh đeo khẩu trang và tiếp tục làm thủ tục; “CÓ”", TextFormat.Bold);
            mask.AddText(" ");
            mask.AddFormattedText("từ 03 triệu chứng", TextFormat.Underline);
            mask.AddText(" thì chuyển người bệnh đến phòng khám sàng lọc ");
            English(
                mask,
                "(Instruct the patient to wear a mask and continue with registration; if “YES” to 3 or more symptoms, refer the patient to the screening clinic.)");
        }

        private Row AddInfectionRow(Table table, int number, string key, string vietnamese, string english)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            row.Cells[0].AddParagraph($"{number}.");
            Text(row.Cells[2].AddParagraph(), vietnamese, english);
            CenteredBox(row.Cells[3], Has(key, "yes"));
            CenteredBox(row.Cells[4], Has(key, "no"));
            return row;
        }

        // ----- C -----

        private void AddEvaluation()
        {
            AddHeading("C – ĐÁNH GIÁ ", "(ASSESSMENT)");
            // Cột: số thứ tự | tên mục | (Không của mục 3) | Không | Có … ; các dòng gộp cột như bản giấy.
            var table = AddTable([8, 28, 25, 35, 84], bordered: true);

            var visit = table.AddRow();
            visit.KeepWith = 1;
            Number(visit, 1);
            visit.Cells[0].MergeDown = 1;
            visit.Cells[1].MergeRight = 1;
            visit.Cells[1].MergeDown = 1;
            Text(visit.Cells[1].AddParagraph(), "Lý do đến khám\n", "(Reason for visit)", bold: true);
            visit.Cells[3].MergeRight = 1;
            Option(visit.Cells[3].AddParagraph(), Has("visitReason", "followUp"), "Tái khám theo hẹn ", "(Follow-up appointment)");
            var newPatient = table.AddRow();
            newPatient.Cells[3].MergeRight = 1;
            Specify(newPatient.Cells[3], "visitReason", "newPatient", "Người bệnh mới, ghi rõ ", "(New patient, specify)", "visitReasonDetail");

            var allergies = table.AddRow();
            Number(allergies, 2);
            allergies.Cells[1].MergeRight = 1;
            Text(allergies.Cells[1].AddParagraph(), "Dị ứng ", "(Allergies)", bold: true);
            Option(allergies.Cells[3].AddParagraph(), Has("allergies", "none"), "Không ", "(No)");
            Specify(allergies.Cells[4], "allergies", "yes", "Có, ghi rõ ", "(Yes, specify)", "allergiesDetail");

            var mental = table.AddRow();
            mental.KeepWith = 1;
            Number(mental, 3);
            mental.Cells[0].MergeDown = 1;
            mental.Cells[1].MergeRight = 3;
            Text(mental.Cells[1].AddParagraph(), "Trạng thái tinh thần: đáp ứng phù hợp ", "(Mental status: appropriate response)", bold: true);
            var mentalAnswer = table.AddRow();
            Option(mentalAnswer.Cells[1].AddParagraph(), Has("mentalStatusAppropriate", "no"), "Không ", "(No)");
            mentalAnswer.Cells[2].MergeRight = 2;
            Specify(mentalAnswer.Cells[2], "mentalStatusAppropriate", "yes", "Có, ghi rõ ", "(Yes, specify)", "mentalStatusDetail");

            var barriers = table.AddRow();
            barriers.KeepWith = 1;
            Number(barriers, 4);
            barriers.Cells[1].MergeRight = 3;
            Text(barriers.Cells[1].AddParagraph(), "Trở ngại chăm sóc ", "(Barriers to care)", bold: true);
            AddBarrier(table, "barrierLanguage", "Trở ngại về ngôn ngữ ", "(Language)");
            AddBarrier(table, "barrierCognitive", "Trở ngại về nhận thức ", "(Cognitive)");
            AddBarrier(table, "barrierSensory", "Trở ngại về giác quan ", "(Sensory)");
            AddBarrier(table, "barrierReligious", "Trở ngại về tôn giáo ", "(Religious)");
            AddBarrier(table, "barrierCultural", "Trở ngại về văn hóa ", "(Cultural)");
            AddBarrier(table, "barrierMobility", "Trở ngại về vận động ", "(Mobility)");

            var living = table.AddRow();
            Number(living, 5);
            living.Cells[1].MergeRight = 1;
            Text(living.Cells[1].AddParagraph(), "Tình trạng sinh sống\n", "(Living status)", bold: true);
            Option(living.Cells[3].AddParagraph(), Has("livingStatus", "alone"), "Sống một mình\n", "(Lives alone)");
            Option(living.Cells[4].AddParagraph(), Has("livingStatus", "withFamily"), "Sống với người thân\n", "(Lives with family)");

            AddPain(table);
        }

        private void AddBarrier(Table table, string key, string vietnamese, string english)
        {
            var row = table.AddRow();
            row.Cells[0].MergeRight = 2;
            Text(row.Cells[0].AddParagraph(), vietnamese, english);
            Option(row.Cells[3].AddParagraph(), Has(key, "no"), "Không ", "(No)");
            Specify(row.Cells[4], key, "yes", "Có, giải thích ", "(Yes, specify)", key + "Detail");
        }

        private void AddPain(Table table)
        {
            var title = table.AddRow();
            title.KeepWith = 2;
            Number(title, 6);
            title.Cells[1].MergeRight = 3;
            var heading = title.Cells[1].AddParagraph();
            Text(heading, "Đánh giá đau ", "(Pain assessment)", bold: true);
            heading.AddText(":");
            var current = table.AddRow();
            current.Cells[0].MergeRight = 2;
            Text(current.Cells[0].AddParagraph(), "Hiện đang đau ", "(Current pain)");
            Option(current.Cells[3].AddParagraph(), Has("currentPain", "no"), "Không ", "(No)");
            var yes = current.Cells[4].AddParagraph();
            Box(yes, Has("currentPain", "yes"));
            yes.AddText("Có, ");
            yes.AddFormattedText("điền các tính chất bên dưới", TextFormat.Italic | TextFormat.Underline);
            yes.AddText(" ");
            English(yes, "(Yes, complete below)");

            var details = table.AddRow();
            details.Cells[0].MergeRight = 4;
            var where = details.Cells[0].AddParagraph();
            where.Format.TabStops.AddTabStop(Unit.FromMillimeter(88));
            Text(where, "Thời gian bắt đầu đau ", "(Onset)");
            where.AddText($": {Value("painOnset")}");
            where.AddTab();
            Text(where, "Vị trí ", "(Location)");
            where.AddText($": {Value("painLocation")}");
            var score = details.Cells[0].AddParagraph();
            Text(score, "Thang điểm đau ", "(Pain score)");
            score.AddText($": {Value("painScore", "…….")}/10");
            var scale = details.Cells[0].AddParagraph();
            Text(scale, "Theo thang điểm ", "(scale used)");
            scale.AddText(": ");
            foreach (var (value, label) in new[] { ("nrs", "NRS"), ("wongBaker", "Wong – Baker"), ("flacc", "FLACC"), ("cries", "CRIES") })
            {
                Option(scale, Has("painScale", value), label, null);
                scale.AddText(InlineGap);
            }
        }

        // ----- C.7 Dinh dưỡng -----

        private void AddNutrition()
        {
            var measures = AddTable([8, 172], bordered: true).AddRow();
            Number(measures, 7);
            var cell = measures.Cells[1];
            var heading = cell.AddParagraph();
            Text(heading, "Sàng lọc nguy cơ dinh dưỡng ", "(Nutrition risk screening)", bold: true);
            heading.AddText(":");
            AddMeasure(cell, "Chiều cao ", "(Height)", "height", "cm");
            AddMeasure(cell, "Cân nặng ", "(Weight)", "weight", "kg");
            AddMeasure(cell, "Chỉ số khối cơ thể ", "(Body Mass Index)", "bmi", "kg/m²");
            AddMeasure(cell, "Cân nặng 3 tháng trước (nếu có)/ ", "Weight 3 months ago (if available)", "weight3MonthsAgo", "kg");
            AddMeasure(cell, "% sụt cân trong 3 tháng (nếu sụt cân)/ ", "% Weight loss over 3 months (if weight loss)", "weightLossPercent", "%");
            var formula = cell.AddParagraph();
            formula.Format.LeftIndent = Unit.FromMillimeter(5);
            formula.Format.Font.Size = Math.Min(9, fontSize - 1.5);
            English(formula, "(Cân nặng hiện tại – cân nặng 3 tháng trước)/cân nặng hiện tại - (Current weight – weight 3 months ago)/Current weight");

            // Chỉ in thang điểm của nhóm người bệnh (bệnh viện yêu cầu 24/12/2026): bệnh nhi không in phần người lớn và ngược lại.
            if (Has(OutpatientAssessmentDefinitions.NutritionGroupKey, OutpatientAssessmentDefinitions.NutritionPediatric))
            {
                AddPediatricScale();
            }
            else
            {
                AddAdultScale();
            }
        }

        private void AddMeasure(Cell cell, string vietnamese, string english, string key, string unit)
        {
            var line = cell.AddParagraph();
            line.Format.TabStops.AddTabStop(Unit.FromMillimeter(128));
            Text(line, vietnamese, english);
            line.AddTab();
            line.AddText($": {Value(key, "………")} {unit}");
        }

        private void AddAdultScale()
        {
            var table = AddTable([24, 34, 56, 66], bordered: true);
            var title = table.AddRow();
            title.KeepWith = 4;
            title.Cells[0].MergeRight = 3;
            Text(title.Cells[0].AddParagraph(), "Dành cho người lớn ", "(For adults)", bold: true);
            var head = table.AddRow();
            head.VerticalAlignment = VerticalAlignment.Center;
            Centered(head.Cells[0], "Điểm\n", "(Score)", bold: true);
            Centered(head.Cells[1], "Giá trị BMI\n", "(BMI Value)", bold: true);
            Centered(head.Cells[2], "Tỷ lệ % sụt cân trong 3 tháng gần đây\n", "(% Weight Loss (past 3 months))", bold: true);
            Centered(
                head.Cells[3],
                "Người bệnh có bệnh lý cấp hoặc gần như không ăn gì trong hơn 5 ngày qua không?\n",
                "(Acute illness / Nil per os > 5 days)",
                bold: true);
            (string Bmi, string BmiText, string Loss, string LossText, string? Acute, string Vietnamese, string? English)[] rows =
            [
                ("atLeast20", "≥ 20", "below5", "< 5%", "no", "Không ", "(No)"),
                ("from18_5to20", "18,5 – 20,0", "from5to10", "5 – 10%", null, string.Empty, null),
                ("below18_5", "< 18,5", "above10", "> 10%", "yes", "Có ", "(Yes)"),
            ];
            for (var i = 0; i < rows.Length; i++)
            {
                var row = table.AddRow();
                Centered(row.Cells[0], i.ToString(CultureInfo.InvariantCulture), null, bold: true);
                ScaleOption(row.Cells[1], 6, Has("adultBmiScore", rows[i].Bmi), rows[i].BmiText, null);
                ScaleOption(row.Cells[2], 14, Has("adultWeightLossScore", rows[i].Loss), rows[i].LossText, null);
                if (rows[i].Acute is { } acute)
                {
                    ScaleOption(row.Cells[3], 21, Has("adultAcuteIllnessScore", acute), rows[i].Vietnamese, rows[i].English);
                }
            }

            int? total = document.Scores.TryGetValue("adultNutritionTotal", out var score) ? score.Total : null;
            var totals = AddTable([24, 23, 23, 22, 22, 22, 22, 22], bordered: true);
            var sum = totals.AddRow();
            sum.KeepWith = 1;
            sum.VerticalAlignment = VerticalAlignment.Center;
            Centered(sum.Cells[0], "Tổng\n", "(Total score)", bold: true);
            for (var points = 0; points <= 6; points++)
            {
                var cell = sum.Cells[points + 1].AddParagraph();
                cell.Format.Alignment = ParagraphAlignment.Center;
                Option(cell, total == points, points.ToString(CultureInfo.InvariantCulture), null);
            }

            var risk = totals.AddRow();
            Centered(risk.Cells[0], "Nguy cơ\n", "(Risk level)", bold: true);
            Centered(risk.Cells[1], "Không\n", "(None)");
            Centered(risk.Cells[2], "Trung bình\n", "(Moderate)");
            risk.Cells[3].MergeRight = 2;
            Centered(risk.Cells[3], "Cao\n", "(High)");
            risk.Cells[6].MergeRight = 1;
            Centered(risk.Cells[6], "Rất cao\n", "(Very High)");
        }

        private static void ScaleOption(Cell cell, double indentMm, bool selected, string vietnamese, string? english)
        {
            var paragraph = cell.AddParagraph();
            paragraph.Format.LeftIndent = Unit.FromMillimeter(indentMm);
            Option(paragraph, selected, vietnamese, english);
        }

        private void AddPediatricScale()
        {
            var note = section.AddParagraph();
            note.Format.SpaceBefore = Unit.FromPoint(6);
            note.Format.KeepWithNext = true;
            note.AddFormattedText($"Dành cho bệnh nhi (< {document.PediatricYears} tuổi) – thang điểm ", TextFormat.Bold);
            English(note, "PNST", bold: true);
            note.AddText(" ");
            English(
                note,
                $"(For pediatric patients (< {document.PediatricYears} years old) – PNST scale)\nRiêng đối với trẻ sơ sinh (<28 ngày tuổi) sẽ dùng biểu mẫu “Phiếu sàng lọc và đánh giá dinh dưỡng bệnh nhi sơ sinh (DD-05)” (For neonates < 28 days, use “Neonatal Nutrition Screening and Assessment Form (DD-05)”).");
            var table = AddTable([132, 24, 24], bordered: false);
            var head = table.AddRow();
            head.KeepWith = 4;
            Centered(head.Cells[0], "Yếu tố nguy cơ ", "(Risk Factor)", bold: true);
            Centered(head.Cells[1], "Có ", "(Yes)", bold: true);
            Centered(head.Cells[2], "Không ", "(No)", bold: true);
            foreach (var (key, vietnamese, english) in new[]
            {
                ("pnstWeightLoss", "Bé có sụt cân không chủ đích gần đây không?\n", "(Unintentional recent weight loss?)"),
                ("pnstPoorWeightGain", "Bé có chậm tăng cân trong vài tháng gần đây không?\n", "(Poor weight gain in recent months?)"),
                ("pnstPoorIntake", "Bé có ăn kém trong vài tuần gần đây không?\n", "(Poor oral intake in recent weeks?)"),
                ("pnstNoticeableLoss", "Bé có sụt cân một cách rõ ràng không?\n", "(Noticeable weight loss?)"),
            })
            {
                var row = table.AddRow();
                row.VerticalAlignment = VerticalAlignment.Center;
                Text(row.Cells[0].AddParagraph(), vietnamese, english);
                CenteredBox(row.Cells[1], Has(key, "yes"));
                CenteredBox(row.Cells[2], Has(key, "no"));
            }
        }

        // ----- D, chữ ký -----

        private void AddEducation()
        {
            AddHeading("D – NHU CẦU GIÁO DỤC SỨC KHỎE ", "(HEALTH EDUCATION NEEDS)");
            var table = AddTable([51, 31, 98], bordered: true);
            var head = table.AddRow();
            head.KeepWith = 2;
            Centered(head.Cells[0], "Nội dung giáo dục sức khoẻ\n", "(Education topic)", bold: true);
            Centered(head.Cells[1], "Không cần thiết\n", "(Not needed)", bold: true);
            Centered(head.Cells[2], "Cần thiết, thực hiện bảng kiểm bên dưới\n", "(Needed (checklist below))", bold: true);
            AddEducationRow(
                table,
                "nurseEduFall",
                "Phòng ngừa té ngã\n",
                "(Fall prevention)",
                "Đã hướng dẫn phòng ngừa ngã tại nhà\n",
                "(Provided fall prevention counseling at home)");
            AddEducationRow(
                table,
                "nurseEduWound",
                "Chăm sóc vết thương (đánh giá sau khi bác sĩ thăm khám)\n",
                "(Wound care (after physician’s examination))",
                "Đã hướng dẫn người bệnh cách chăm sóc vết thương sau thủ thuật\n",
                "(Provided patient education on wound care after procedure)");
        }

        private void AddEducationRow(Table table, string key, string topic, string topicEnglish, string done, string doneEnglish)
        {
            var row = table.AddRow();
            Text(row.Cells[0].AddParagraph(), topic, topicEnglish);
            CenteredBox(row.Cells[1], Has(key, "notNeeded"));
            Option(row.Cells[2].AddParagraph(), Has(key, "provided"), done, doneEnglish);
        }

        private void AddStaffSignature()
        {
            var signed = document.HospitalConfirmation;
            var table = AddTable([80, 100], bordered: false);
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(6);
            row.KeepWith = 1;
            row.Cells[0].MergeRight = 1;
            var date = row.Cells[0].AddParagraph();
            date.Format.Alignment = ParagraphAlignment.Right;
            string Part(string format, string blank) => signed?.ConfirmedAt.ToString(format, CultureInfo.InvariantCulture) ?? blank;
            Text(date, $"{Part("HH", "....")} giờ ", "(hour)");
            Text(date, $" {Part("mm", "....")} phút ", "(minute)");
            Text(date, ", ngày ", "(day)");
            Text(date, $" {Part("dd", "....")} tháng ", "(month)");
            Text(date, $" {Part("MM", "....")} năm ", "(year)");
            date.AddText($" {Part("yyyy", "20....")}");
            if (signed is { IsApprovedTime: true })
            {
                date.AddText(" (giờ được duyệt)");
            }

            var cell = table.AddRow().Cells[1];
            Centered(cell, IsDoctor ? "Bác sĩ thực hiện " : "Điều dưỡng thực hiện ", IsDoctor ? "(Physician in charge)" : "(Nurse in charge)", bold: true);
            Centered(cell, "(Ký, ghi rõ họ tên) ", "(Signature and Full Name)");
            if (signed is null)
            {
                return;
            }

            if (signed.ImagePng is { } image)
            {
                var frame = document.SignatureFrame is { } frameImage ? SignatureFramePrint.Prepare(frameImage.Content) : null;
                AddFittedImage(cell, frame?.Compose(image) ?? SignatureImage.Colorize(image), SignatureWidthMm, SignatureHeightMm);
            }

            var name = cell.AddParagraph();
            name.Format.Alignment = ParagraphAlignment.Center;
            name.AddFormattedText(signed.Name, TextFormat.Bold);
            if (signed.Title is { Length: > 0 } title)
            {
                AddSmallLine(cell, title);
            }
        }

        // ----- Phần dùng chung -----

        private Table AddTable(double[] widthsMm, bool bordered)
        {
            var table = section.AddTable();
            table.LeftPadding = Unit.FromMillimeter(1);
            table.RightPadding = Unit.FromMillimeter(1);
            if (bordered)
            {
                table.Borders.Width = 0.5;
                table.Borders.Color = Line;
            }

            foreach (var width in widthsMm)
            {
                table.AddColumn(Unit.FromMillimeter(width));
            }

            return table;
        }

        private void AddHeading(string vietnamese, string english)
        {
            var heading = section.AddParagraph();
            if (IsDoctor)
            {
                heading.Format.Shading.Color = DoctorBand;
            }

            heading.Format.Alignment = ParagraphAlignment.Center;
            heading.Format.SpaceBefore = Unit.FromPoint(5);
            heading.Format.SpaceAfter = Unit.FromPoint(1);
            heading.Format.KeepWithNext = true;
            heading.AddFormattedText(vietnamese, TextFormat.Bold);
            English(heading, english, bold: true);
        }

        private bool Has(string key, string value) => SelectedValues(data[key]).Contains(value);

        private string Value(string key, string blank = "") =>
            FormatValue(BlockTypes.Text, data[key]) is { Length: > 0 } text ? text : blank;

        private static void Number(Row row, int number) => row.Cells[0].AddParagraph().AddFormattedText($"{number}.", TextFormat.Bold);

        /// <summary>Ô "Có, ghi rõ: …": phần ghi rõ chỉ in khi ô này được chọn.</summary>
        private void Specify(Cell cell, string key, string value, string vietnamese, string english, string detailKey)
        {
            var paragraph = cell.AddParagraph();
            Option(paragraph, Has(key, value), vietnamese, english);
            paragraph.AddText($": {(Has(key, value) ? Value(detailKey) : string.Empty)}");
        }

        private static void Centered(Cell cell, string vietnamese, string? english, bool bold = false)
        {
            var paragraph = cell.AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            Text(paragraph, vietnamese, english, bold);
        }

        private static void CenteredBox(Cell cell, bool selected)
        {
            var paragraph = cell.AddParagraph();
            paragraph.Format.Alignment = ParagraphAlignment.Center;
            AddBox(paragraph, selected);
        }

        private static void Box(Paragraph paragraph, bool selected)
        {
            AddBox(paragraph, selected);
            paragraph.AddText("\u00A0");
        }

        private static void Option(Paragraph paragraph, bool selected, string vietnamese, string? english)
        {
            Box(paragraph, selected);
            Text(paragraph, vietnamese, english);
        }

        /// <summary>Tiếng Việt chữ đứng, tiếng Anh nghiêng màu xanh; <paramref name="bold"/> chỉ in đậm phần tiếng Việt.</summary>
        private static void Text(Paragraph paragraph, string vietnamese, string? english, bool bold = false)
        {
            paragraph.AddFormattedText(vietnamese, bold ? TextFormat.Bold : TextFormat.NotBold);
            if (english is not null)
            {
                English(paragraph, english);
            }
        }

        private static FormattedText English(Paragraph paragraph, string text, bool bold = false)
        {
            var run = paragraph.AddFormattedText(text, bold ? TextFormat.Bold | TextFormat.Italic : TextFormat.Italic);
            run.Color = Blue;
            return run;
        }
    }
}
