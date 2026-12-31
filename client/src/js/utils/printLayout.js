// Layout fixes the print stylesheet cannot express. They measure the report in its hidden
// iframe, which printReport sizes to the printable width of a letter page.

// 1in = 96 CSS px. Letter is 8.5in x 11in; the report layout prints with .5in margins.
export const PRINT_WIDTH_PX = 7.5 * 96;
const PAGE_HEIGHT_PX = 10 * 96;
// Allowance for margins that collapse out of a section and still take up space on the page.
const PAGE_SLACK_PX = 24;
const MIN_FIT_FONT_PT = 7;

const height = (element) => element.getBoundingClientRect().height;

const pagesFor = (section) => Math.max(1, Math.ceil(height(section) / (PAGE_HEIGHT_PX - PAGE_SLACK_PX)));

// Splits a section's table rows onto copies of the section until each copy fits one page.
const splitSection = (section) => {
  let current = section;
  while (height(current) > PAGE_HEIGHT_PX - PAGE_SLACK_PX && current.querySelectorAll('tbody tr').length > 1) {
    const next = current.cloneNode(true);
    const nextBody = next.querySelector('tbody');
    nextBody.replaceChildren();
    const body = current.querySelector('tbody');
    while (height(current) > PAGE_HEIGHT_PX - PAGE_SLACK_PX && body.rows.length > 1) {
      nextBody.prepend(body.rows[body.rows.length - 1]);
    }
    current.after(next);
    current = next;
  }
};

// Each owner's letter must start on the front of a sheet when printed duplex, or the back of one
// owner's last sheet would carry the next owner's details and verification key.
export const padLettersForDuplex = (doc) => {
  doc.querySelectorAll('article.letter').forEach((letter) => {
    letter.querySelectorAll(':scope > section.equipment').forEach(splitSection);
    const pages = [...letter.querySelectorAll(':scope > section')].reduce((total, section) => total + pagesFor(section), 0);
    if (pages % 2 === 1) {
      const blank = doc.createElement('section');
      blank.className = 'blank-page';
      letter.append(blank);
    }
  });
};

// Shrinks each [data-fit-name] element until it fits its parent. Returns the names that cannot fit.
export const fitText = (doc) => {
  const overflowing = [];
  doc.querySelectorAll('[data-fit-name]').forEach((element) => {
    const box = element.parentElement;
    const fits = () => element.scrollHeight <= box.clientHeight;
    let size = parseFloat(doc.defaultView.getComputedStyle(element).fontSize) * 0.75; // px to pt
    while (!fits() && size > MIN_FIT_FONT_PT) {
      size -= 0.5;
      element.style.fontSize = `${size}pt`;
    }
    if (!fits()) overflowing.push(element.dataset.fitName);
  });
  return overflowing;
};
