/** @type {import('tailwindcss').Config} */
module.exports = {
  content: [
    "./src/**/*.{html,ts}",
  ],
  theme: {
    extend: {
      // The new look, which starts with the product page
      colors: {
        ground: '#F3F4F2',
        ink: '#14181A',
        muted: '#59625F',
        line: '#C6CBC7',
        sale: '#C4361A',
      },
      fontFamily: {
        shop: ['"Be Vietnam Pro"', 'sans-serif'],
      },
    },
  },
  plugins: [],
  important: true
}