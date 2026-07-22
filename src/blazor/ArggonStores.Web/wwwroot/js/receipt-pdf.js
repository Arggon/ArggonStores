let pdfjs;

async function ensurePdfjs() {
  if (!pdfjs) {
    pdfjs = await import('/lib/pdfjs/pdf.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/lib/pdfjs/pdf.worker.mjs';
  }
  return pdfjs;
}

export async function renderPdfOnCanvas(bytes, container) {
  const pdfjsLib = await ensurePdfjs();

  container.innerHTML = '';

  const loadingTask = pdfjsLib.getDocument({ data: bytes });
  const pdf = await loadingTask.promise;

  const maxWidth = 400;
  const containerWidth = Math.min(container.clientWidth, maxWidth);

  for (let i = 1; i <= pdf.numPages; i++) {
    const page = await pdf.getPage(i);
    const unscaledViewport = page.getViewport({ scale: 1 });

    const scale = containerWidth / unscaledViewport.width;
    const viewport = page.getViewport({ scale });

    const canvas = document.createElement('canvas');
    canvas.style.display = 'block';
    canvas.style.margin = '0 auto';
    canvas.height = viewport.height;
    canvas.width = viewport.width;

    container.appendChild(canvas);

    const context = canvas.getContext('2d');
    await page.render({ canvasContext: context, viewport }).promise;
  }
}

export function createPdfBlobUrl(bytes) {
  const array = new Uint8Array(bytes);
  const blob = new Blob([array], { type: 'application/pdf' });
  return URL.createObjectURL(blob);
}

export function downloadFromBlobUrl(url, filename) {
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.style.display = 'none';
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
}

export function revokeObjectUrl(url) {
  URL.revokeObjectURL(url);
}
