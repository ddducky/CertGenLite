# CertGenLite
[Русский язык](README.ru.md)

An automated certificate generator for Windows 10 and 11, x64, .NET Framework 4.8. 
Unzip the archive into a regular folder and run CertGenLite.exe. No installation or Microsoft Excel is required. All data is processed on the computer.

 Quick start

1. At startup, an example with three entries is shown. Select a folder using the “Browse” button and click “Create Certificates” to try exporting. For a clean layout, click “New”.
2. Select a template in the “Template” line. PNG, JPG, JPEG, TIFF, BMP, GIF, and PDF are supported. If no template is selected, the built‑in A4 sheet is used. For PDF, the first page is taken; for a multi‑page image, the first frame is taken.
3. Prepare the data according to the Example.xlsx or Example.csv sample. The first line contains the column names; then, one person per line. If there are no names, uncheck the “First line is headers” box before uploading. Select the table in the “Data” line. To read the updated file again, select it once more.
4. Edit the fields on the left. To the right of the title, you can see the value for the selected record. The “From Table” button recreates fields for all columns. “+ Field” adds text with the formatting of the selected field. “Delete” removes the text only from the layout.
5. Drag the text onto the sheet. Pull the corner or side of the frame to change its size. The field is slightly pulled towards the center horizontally. Hold Alt to move freely. After clicking on the field, the arrows move it by 1 pixel; with Shift, by 10. Double-clicking moves the cursor to the field text.
6. Check several entries using the arrows at the top right, or enter a number and press Enter. At the bottom, you can hide the borders and zoom in on the sheet. Clicking on the scale percentage fits the entire sheet into the window. The vertical separator of the panels can be moved.
7. Select the folder, format, and number of copies for each entry. Click the blue button. The program will prompt you to open the folder upon completion.

 Combining columns

For the “First name”, “Last name”, and “School” columns, specify {First name} {Last name} in one field, and in another field, “Participant from {School}”. Delete the unnecessary field. The “+ Column” button inserts a link at the cursor position or replaces the selected fragment. The text outside the curly braces is the same on all certificates. The names must match the headers, including case. If there is no link to the required column, the export is blocked and a tooltip appears.

 Decoration

The size is specified in pixels of the original template. 100% opacity means the text is fully visible, 0% means it is invisible. “Text wrapping” enables wrapping by width. You can use Enter to explicitly break a line. “Reduce to frame” adjusts the size for each entry separately, without exceeding the specified size. Without this option, everything outside the frame is cropped. Frames, markers, and the editor’s shadow are not displayed. Fonts that are unavailable on the computer can be replaced with Segoe UI when opening the project.

 Formats and limitations

- XLSX and XLSM are read from the first sheet. Empty lines are skipped. Macros are not executed, formulas are not recalculated. Save the recalculated workbook before importing. For complex number, percentage, number, date, and time formats, it is better to use text cells or CSV. Save the old XLS file in XLSX or CSV first.
- CSV, TSV, and TXT support semicolon, comma, and tab delimiters. UTF-8, UTF-16 with BOM, and Windows-1251 encodings. Supports up to 256 columns, 3 million cells, and files up to 64 MB.
- Raster templates up to 50 megapixels, up to 16,000 px per side. PNG and JPG output preserves the original resolution. Transparent backgrounds are converted to white. When preparing an image for printing, check its DPI.
- The PDF template is converted into an image at up to 300 dpi, with a limit of 32 megapixels and 8000 px per side. The output PDF contains raster pages without a separate text layer. For multi‑page PDFs, copies are generated in sequence for each record.
- The names of individual files contain the record number, the value of the first column, and, if necessary, the copy number. For matches, a sequential number is added. If the export is interrupted, the finished files will be saved; the unfinished overall PDF is deleted.
- “Save Project” (Ctrl+S) creates a .cgl file with field placement, formatting, paths, and export settings. The source data and template are stored separately. When transferring to another computer, place them next to the project and check the output folder. “Open Project” will re‑read the table from the file.

 Source code build

In the source code directory, open CertGenLite.csproj in Visual Studio with support for desktop applications.NET, .NET Framework 4.8 Developer Pack and Windows SDK 10.0.26100.0. Or run build.cmd from the same folder. The script finds MSBuild via vswhere and selects the installed Windows SDK. The result is in bin\Release. To check, run CertGenLite.exe with the --test argument in a separate working folder with copies of Example.xlsx and Example.csv. Diagnostics are recorded in test.log and, in case of an error, in failure.log. The check creates test files in the current folder.
