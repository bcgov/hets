import { showErrorDialog, unhandledApiError } from '../actions';
import { HttpError, buildApiPath, request, toApiError } from './http';
import { PRINT_WIDTH_PX, fitText, padLettersForDuplex } from './printLayout';

// Keep the current HETS screen and its filters in place while printing the report.
export const printReport = (path, { query, body } = {}) => async (dispatch) => {
  let frame;
  try {
    const response = await dispatch(request(buildApiPath(path), {
      method: body ? 'POST' : 'GET',
      querystring: { ...query, print: true },
      headers: body ? { Accept: 'text/html', 'Content-Type': 'application/json' } : { Accept: 'text/html' },
      body: body && JSON.stringify(body),
    }));
    if (response.getResponseHeader('Content-Type')?.split(';')[0] !== 'text/html') {
      throw new Error('The server could not provide a printable report.');
    }

    frame = document.createElement('iframe');
    frame.title = 'Printable report';
    frame.tabIndex = -1;
    // Lay the report out at the printable page width so printLayout can measure it.
    frame.style.cssText = `position:fixed; left:-${2 * PRINT_WIDTH_PX}px; width:${PRINT_WIDTH_PX}px; height:0; border:0;`;
    frame.setAttribute('scrolling', 'no');
    frame.setAttribute('sandbox', 'allow-same-origin allow-modals');
    await new Promise((resolve, reject) => {
      frame.onload = resolve;
      frame.onerror = () => reject(new Error('The printable report could not be loaded.'));
      frame.srcdoc = response.responseText;
      document.body.appendChild(frame);
    });

    const overflowing = fitText(frame.contentDocument);
    if (overflowing.length > 0) {
      throw new Error(`These addresses are too long to fit on a label: ${overflowing.join(', ')}. Shorten them and try again.`);
    }
    padLettersForDuplex(frame.contentDocument);

    const reportWindow = frame.contentWindow;
    // Browsers use the top-level page title for the suggested PDF filename.
    const previousTitle = document.title;
    const reportTitle = frame.contentDocument.title;
    document.title = reportTitle;
    const finish = () => {
      if (document.title === reportTitle) document.title = previousTitle;
      frame.remove();
    };
    reportWindow.addEventListener('afterprint', finish, { once: true });
    try {
      reportWindow.focus();
      reportWindow.print();
    } catch (error) {
      finish();
      throw error;
    }
  } catch (error) {
    frame?.remove();
    // HTTP failures go through the API error dialog, which handles expired sessions.
    dispatch(error instanceof HttpError ? unhandledApiError(toApiError(error)) : showErrorDialog(error));
  }
};
