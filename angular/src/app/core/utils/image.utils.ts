export async function compressImage(base64Image: string, maxSizeKB: number = 500): Promise<string> {
  return new Promise((resolve) => {
    const img = new Image();
    img.src = base64Image;

    img.onload = () => {
      const canvas = document.createElement('canvas');
      const ctx = canvas.getContext('2d');

      if (!ctx) {
        resolve(base64Image); // Return original in case of error
        return;
      }

      // Size check
      const originalSizeKB = getBase64SizeKB(base64Image);
      let { width, height } = img;
      const maxDimension = 1280; // Standard HD size is sufficient
      const needsResize = width > maxDimension || height > maxDimension;

      if (originalSizeKB <= maxSizeKB && !needsResize) {
        resolve(base64Image);
        return;
      }

      // Resize logic
      if (needsResize) {
        if (width > height) {
          height = (height * maxDimension) / width;
          width = maxDimension;
        } else {
          width = (width * maxDimension) / height;
          height = maxDimension;
        }
      }

      canvas.width = width;
      canvas.height = height;
      ctx.drawImage(img, 0, 0, width, height);

      // Compression loop
      let quality = 0.9;
      let compressed = canvas.toDataURL('image/jpeg', quality);

      while (getBase64SizeKB(compressed) > maxSizeKB && quality > 0.1) {
        quality -= 0.1;
        compressed = canvas.toDataURL('image/jpeg', quality);
      }

      resolve(compressed);
    };

    img.onerror = () => resolve(base64Image); // Fail-safe
  });
}

export function getBase64SizeKB(base64String: string): number {
  // Skip 'data:image/jpeg;base64,' part and calculate
  const base64Data = base64String.includes(',') ? base64String.split(',')[1] : base64String;
  return (base64Data.length * 0.75) / 1024;
}
