' MACHINE CODE ACROSS SEVERAL REM LINES
' Between the text of one REM line and the next are 6 bytes: ENTER, the line number (2), the length (2) and REM.
' The code in line 1 reads a message from line 2, then jumps to code after it. The compiler keeps the 6 bytes, so the
' addresses are right.
'
' line 1:  23760  LD HL,23784       ; 23760 + 18 bytes here + 6 bytes between the lines
'                 LD B,5
'                 print B characters from HL with RST 16
'                 JP 23789
' line 2:  23784  DEFB "HELLO"
'          23789  LD BC,64 : RET
1 REM {0x21E85C06057ED72310FBC3ED5C0000000000}
2 REM {0x48454C4C4F014000C9}
10 LET a=USR 23760
20 PRINT : PRINT "Returned ";a
