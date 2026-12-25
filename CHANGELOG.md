# What's new

## 0.3.1

Better

- Rows stay where they are while sizes arrive. A list in the order of size is sorted once, when nobody points at it
- The details of a program show its address in the registry

## 0.3.0

New

- The first start is one small window with one question, whether uninstallers should work quietly

Better

- A search without a result says what to do next
- On Windows, a switch says On or Off

## 0.2.0

New

- A Leftovers page, for apps that were removed with something else or just deleted
- Details of each app: its version, its folder, its page on the internet, and all that belongs to it
- A menu for each app and for the whole list, also with a right click
- Select all, or several in a row with Shift
- Save the list as a table or as text
- Changes or repairs a program, when its maker offers that
- On Windows, an entry in the menu of files, if you turn it on
- On a Mac, its icon in the Dock, where you can drop apps, and its menus at the top of the screen
- New commands: `show`, `change`, and `clean`

Better

- After a removal you are back in the list at once, with a line that says what was done
- The list is there much sooner on a PC with many Store apps
- An app whose uninstaller is missing goes straight to its files
- It says so when the computer has to be restarted, or when the drive of an app is not connected

Fixed

- Pages no longer slide over the title
- Another removal can start as soon as one is done, wherever you were
- What is ticked stays ticked when you remove something else
- On a Mac, the title of the page now follows a removal until it is done
- On a Mac, copying and pasting work in the search box, and Command and Q asks when something is still going on
- On a Mac and on Linux, the commands count sizes as the window and the system do
- Buttons take the right color when the computer changes to dark or light
- On Linux, the bar of the desktop no longer takes the window for OddSnap

## 0.1.0

The first version.

- One list of everything that is installed, with its size, its date and when you last used it
- Removes apps with their own uninstaller first, then shows what they left behind
- Every leftover says why it belongs to the app, and only certain ones are selected
- Leftovers can be put back from the history
- Everything also works as a command: `odduninstaller`, in every new terminal
