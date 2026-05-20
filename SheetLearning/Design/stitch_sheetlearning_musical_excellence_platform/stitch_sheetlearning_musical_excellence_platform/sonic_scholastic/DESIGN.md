---
name: Sonic Scholastic
colors:
  surface: '#f8f9fd'
  surface-dim: '#d9dade'
  surface-bright: '#f8f9fd'
  surface-container-lowest: '#ffffff'
  surface-container-low: '#f2f3f7'
  surface-container: '#edeef2'
  surface-container-high: '#e7e8ec'
  surface-container-highest: '#e1e2e6'
  on-surface: '#191c1f'
  on-surface-variant: '#474554'
  inverse-surface: '#2e3134'
  inverse-on-surface: '#eff1f5'
  outline: '#787586'
  outline-variant: '#c8c4d7'
  surface-tint: '#5847d2'
  primary: '#5341cd'
  on-primary: '#ffffff'
  primary-container: '#6c5ce7'
  on-primary-container: '#faf6ff'
  inverse-primary: '#c6bfff'
  secondary: '#5952af'
  on-secondary: '#ffffff'
  secondary-container: '#a19afd'
  on-secondary-container: '#352c8a'
  tertiary: '#535776'
  on-tertiary: '#ffffff'
  tertiary-container: '#6c6f90'
  on-tertiary-container: '#f8f6ff'
  error: '#ba1a1a'
  on-error: '#ffffff'
  error-container: '#ffdad6'
  on-error-container: '#93000a'
  primary-fixed: '#e4dfff'
  primary-fixed-dim: '#c6bfff'
  on-primary-fixed: '#160066'
  on-primary-fixed-variant: '#4029ba'
  secondary-fixed: '#e3dfff'
  secondary-fixed-dim: '#c5c0ff'
  on-secondary-fixed: '#140067'
  on-secondary-fixed-variant: '#413996'
  tertiary-fixed: '#dfe0ff'
  tertiary-fixed-dim: '#c1c4e9'
  on-tertiary-fixed: '#151935'
  on-tertiary-fixed-variant: '#414563'
  background: '#f8f9fd'
  on-background: '#191c1f'
  surface-variant: '#e1e2e6'
typography:
  display-lg:
    fontFamily: Plus Jakarta Sans
    fontSize: 48px
    fontWeight: '800'
    lineHeight: '1.1'
    letterSpacing: -0.03em
  display-lg-mobile:
    fontFamily: Plus Jakarta Sans
    fontSize: 32px
    fontWeight: '800'
    lineHeight: '1.2'
    letterSpacing: -0.02em
  headline-md:
    fontFamily: Plus Jakarta Sans
    fontSize: 24px
    fontWeight: '700'
    lineHeight: '1.3'
    letterSpacing: -0.02em
  headline-sm:
    fontFamily: Plus Jakarta Sans
    fontSize: 20px
    fontWeight: '700'
    lineHeight: '1.4'
    letterSpacing: -0.01em
  body-lg:
    fontFamily: Inter
    fontSize: 16px
    fontWeight: '500'
    lineHeight: '1.6'
  body-md:
    fontFamily: Inter
    fontSize: 14px
    fontWeight: '400'
    lineHeight: '1.6'
  label-md:
    fontFamily: Inter
    fontSize: 12px
    fontWeight: '600'
    lineHeight: '1.2'
    letterSpacing: 0.05em
rounded:
  sm: 0.25rem
  DEFAULT: 0.5rem
  md: 0.75rem
  lg: 1rem
  xl: 1.5rem
  full: 9999px
spacing:
  unit: 8px
  container-max-width: 1440px
  gutter: 24px
  margin-mobile: 16px
  margin-desktop: 40px
---

## Brand & Style

The design system is built for a premium musical education platform that balances the rigor of classical training with the fluid innovation of modern software. The aesthetic is **Modern Corporate** with a focus on **Precision Minimalism**. It avoids the clutter often found in educational tools, opting instead for high-performance layouts that prioritize focus and "flow state."

The emotional response should be one of quiet confidence—professional enough for conservatories, yet vibrant enough to excite contemporary creators. We achieve this through a "Deep Surface" hierarchy where the navigation resides in a concentrated navy space, while the learning canvas remains airy and light. Substantial whitespace and refined glassmorphism effects on overlays provide a sense of luxury and technical sophistication.

## Colors

The palette is anchored by **Vibrant Purple**, a color associated with creativity and wisdom. This is supported by **Soft Lavender** for interactive states and secondary emphasis. 

A critical distinction in this design system is the use of the **Navy Blue (#1B1F3B)** for "Deep Surfaces." This color is reserved for primary navigation (sidebars) and global headers to provide a strong visual anchor. The rest of the UI breathes within a **Soft Cool Gray** environment, utilizing tiered white surfaces to indicate importance. All borders are kept extremely light to maintain a "borderless" feel while providing just enough definition for clarity.

## Typography

This design system employs a high-contrast typographic pairing. **Plus Jakarta Sans** is used for all headings to inject personality and a modern "tech" feel. It is set with tight tracking and bold weights to create a strong visual hierarchy.

**Inter** handles all functional and body text. By utilizing a **14px base** for standard body text, we allow more information to be displayed on the screen simultaneously—essential for musical notation and complex dashboard views. For labels and metadata, we use Inter in a semi-bold uppercase format to ensure high legibility at small scales.

## Layout & Spacing

The layout follows a **12-column fluid grid** for the main content area, while the sidebar remains fixed at **280px**. We utilize an **8px base spacing scale** to maintain mathematical harmony across all components.

On Desktop, we prioritize generous margins (40px) to give the musical content room to breathe. On Mobile, the layout reflows to a single column with 16px side margins. Padding within cards and containers should scale consistently: use 16px for small components and 24px-32px for large content blocks.

## Elevation & Depth

Hierarchy is established through **Ambient Shadows** and **Tonal Layering**. 

1.  **Level 0 (Background):** #F8F9FD. The base layer.
2.  **Level 1 (Cards/Surfaces):** #FFFFFF with a 1px border (#E0E4F0).
3.  **Level 2 (Active/Floating):** Multi-layered shadow: 
    *   *Shadow A:* 0px 4px 6px rgba(27, 31, 59, 0.04)
    *   *Shadow B:* 0px 10px 15px rgba(27, 31, 59, 0.08)

For overlays, such as dropdowns or modals, we apply a **Subtle Glassmorphism** effect with a 12px backdrop blur and 80% opacity on the surface color. This keeps the user grounded in their previous context while highlighting the new interaction.

## Shapes

The shape language is "Softly Geometric." We avoid overly aggressive rounds to maintain a professional, academic atmosphere. 

Primary cards and major containers use a **12px radius**, providing a distinct frame for content. Interactive elements like buttons and input fields use a slightly tighter **8px radius** to feel more precise and "clickable." This subtle difference in radius helps users subconsciously distinguish between *containers* and *controls*.

## Components

### Buttons
Primary CTAs are high-contrast, utilizing the Vibrant Purple (#6C5CE7) with white text. They should have a subtle inner glow on hover. Secondary buttons use the Soft Lavender (#A29BFE) at 15% opacity with purple text.

### Cards
Cards are the primary content vehicle. They must be pure white (#FFFFFF) with a 1px #E0E4F0 border. The shadow should only appear on hover or when the card is "active" to indicate interactivity.

### Sidebar
The sidebar is the most "weighted" element, using the Navy Blue (#1B1F3B). Icons should be line-art style with a 1.5px stroke, using Lavender for active states and a muted gray-blue for inactive states.

### Input Fields
Inputs should have a white background and a 1px border. On focus, the border transitions to Vibrant Purple, and a 3px soft purple outer glow (spread) is applied to signify the active state.

### Chips & Badges
Used for categorizing musical genres or difficulty levels. These should be pill-shaped with small 12px font sizes and high-contrast text against a subtle tinted background (e.g., Success Green at 10% opacity for "Beginner").