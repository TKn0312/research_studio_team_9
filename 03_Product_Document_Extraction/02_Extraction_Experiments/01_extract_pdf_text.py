from pathlib import Path
import pymupdf


# Find the root of the document-extraction project.
PROJECT_DIR = Path(__file__).resolve().parents[1]

# Path to the original manufacturer PDF.
PDF_PATH = (
    PROJECT_DIR
    / "01_Source_Documents"
    / "Magon_MASTER_BASIC"
    / "manufacturer_catalogue.pdf"
)

# Folder for extracted data.
OUTPUT_DIR = PROJECT_DIR / "03_Extracted_Data"
OUTPUT_PATH = OUTPUT_DIR / "manufacturer_catalogue_text.txt"


def main():
    if not PDF_PATH.exists():
        raise FileNotFoundError(
            f"Manufacturer PDF not found: {PDF_PATH}"
        )

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    with pymupdf.open(PDF_PATH) as pdf:
        extracted_pages = []

        print(f"PDF: {PDF_PATH.name}")
        print(f"Total pages: {len(pdf)}")

        for page_number, page in enumerate(pdf, start=1):
            text = page.get_text("text")

            extracted_pages.append(
                f"\n{'=' * 50}\n"
                f"PAGE {page_number}\n"
                f"{'=' * 50}\n"
                f"{text}"
            )

            print(
                f"Page {page_number}: "
                f"{len(text.strip())} characters extracted"
            )

    extracted_text = "\n".join(extracted_pages)

    OUTPUT_PATH.write_text(
        extracted_text,
        encoding="utf-8"
    )

    print("\nExtraction completed.")
    print(f"Saved to: {OUTPUT_PATH}")
    print(f"Total characters: {len(extracted_text)}")


if __name__ == "__main__":
    main()