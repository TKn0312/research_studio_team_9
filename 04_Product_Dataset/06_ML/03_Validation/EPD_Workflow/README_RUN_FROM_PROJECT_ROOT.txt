SPEC SYNTH AI — EPD FINAL RELEASE WORKFLOW v1.3

This package gives you the complete release workflow and correct folder layout.
It automates QA tracking, structural validation, release gating and packaging.
A human must visually inspect the source PDF pages and sign off; software cannot
truthfully certify that a PDF value matches its source without that review.

MERGE
Merge the package folders into your SpecSynth_AI project root. Keep 04_Product_Dataset
and 06_ML as sibling folders (do not put 06_ML inside 04_Product_Dataset).

RUN FROM PROJECT ROOT IN POWERSHELL
  conda activate arch_ai
  python "06_ML/03_Validation/EPD_Workflow/epd_release_workflow.py" prepare-review --dataset-root "04_Product_Dataset/02_Datasets/02_EPD_Environmental"

PDF QA
Open the seven original PDFs from:
  04_Product_Dataset/02_Datasets/02_EPD_Environmental/06_Source_PDFs/epd_originals_bundle.zip
Review each of the seven products and the relevant PDF pages. In:
  04_Product_Dataset/02_Datasets/02_EPD_Environmental/04_QA_Review/epd_manual_pdf_review_v1.2.csv
Set each of the seven *_check fields and pdf_page_images_reviewed to PASS only after
checking the actual PDF. Enter reviewer and date. Set qa_decision=APPROVED only
when every check for that product passes. Record discrepancies in notes and do
not approve discrepant rows.

PRODUCT IDENTITY REVIEW
Review:
  04_Product_Dataset/02_Datasets/02_EPD_Environmental/02_Product_Mapping/epd_to_catalogue_mapping_v1.2.csv
Set review_status=APPROVED after reviewing each decision. It is valid to approve
UNMATCHED_KEEP_IN_EPD_PARTITION when no exact identity evidence exists. Do not map
based only on shared manufacturer or material family.

NORMALISATION REVIEW
Review:
  04_Product_Dataset/02_Datasets/02_EPD_Environmental/03_Normalisation/epd_normalisation_rules_v1.2.csv
Set approval_status=APPROVED and approved_for_release=True only when the rule is
explicitly supported by the EPD and visually checked. Use approval_status=NOT_APPLICABLE
and approved_for_release=NOT_APPLICABLE when no scaling is allowed/established.
Do not invent factors. Retain GWP values in each EPD's declared reference unit;
do not rank/compare different reference thicknesses as though equivalent. Keep
Module D separate from A-C.

VALIDATE
  python "06_ML/03_Validation/EPD_Workflow/epd_release_workflow.py" validate --dataset-root "04_Product_Dataset/02_Datasets/02_EPD_Environmental"

BUILD RELEASE (only when report says release_eligible=true)
  python "06_ML/03_Validation/EPD_Workflow/epd_release_workflow.py" build-release --dataset-root "04_Product_Dataset/02_Datasets/02_EPD_Environmental"

Release destination:
  04_Product_Dataset/02_Datasets/02_EPD_Environmental/05_Validated_Release/EPD_Environmental_Validated_Release_v1.3/

The release includes CSV source data, QA sign-offs, mapping decisions, approved
normalisation decisions and a SHA-256 manifest. It does not imply independent
product testing, assembly certification, or universal cross-EPD comparability.

ML HANDOFF
After release_eligible=true, begin ML integration using the environmental records
as a separate, provenance-aware dataset. Do not mix them with synthetic scenarios
or ThermalEngine-generated U-value labels. Preserve EPD product identity, declared
unit, lifecycle module, source and review provenance in each ML record.
