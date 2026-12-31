' MACHINE CODE IN HIDDEN LINES
' A line number of 0 can't be edited. One of 10000 or more can't be listed properly. Programmers POKEd such numbers into a
' program to hide a REM. The compiler reads them all, and keeps the code at its address.
' A Spectrum takes a number of 16384 or more as the end of the program, so such a line has to come last.
'
' line 0:      23760  LD BC,1234 : RET
' line 32768:  24022  LD BC,42 : RET
0 REM {0x01D204C9}
10 PRINT "Machine code in hidden lines"
20 PRINT
30 REM The loader of a compiled program goes where the BASIC was, so a hidden line at the end needs a program of about 200 bytes before it.
40 PRINT "Line 0 gives ";USR 23760
50 PRINT "Line 32768 gives ";USR 24022
32768 REM {0x012A00C9}
